using System.Collections.Concurrent;
using System.Security.Cryptography;
using Microsoft.Extensions.DependencyInjection;
using WoD.Sdk.Beta.Be.Foundation.Errors;
using WoD.Sdk.Beta.Be.Foundation.Results;
using WoD.Sdk.Beta.Be.Files;
using WoD.Sdk.Beta.Be.Files.References;
using WoD.Sdk.Beta.Be.Files.Store;
using WoD.Sdk.Beta.Be.Files.Uploads;
using WoD.Sdk.Beta.Be.Files.Urls;

namespace OcharoBlog.Tests.E2E;

/// <summary>An in-memory Files tenant: uploads keep their bytes, idempotency key and app; references attach; links
/// name the file and the asked width; reads return the kept bytes; a file can be corrupted or removed, and the listing
/// made unreachable, to exercise the store's checks and the boot backfill.</summary>
public sealed class TestFiles : IFileUploadsBroker, IFileStoreBroker, IFileReferencesBroker, IFileUrlsBroker
{
    /// <summary>Holds the Files root the tests configure.</summary>
    public const string Url = "https://files.example.test/";

    private readonly ConcurrentDictionary<FileId, FileModel> files = new();
    private readonly ConcurrentDictionary<string, FileId> keys = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<FileId, ConcurrentBag<FileReference>> references = new();
    private readonly ConcurrentDictionary<FileId, byte[]> contents = new();

    private readonly ConcurrentQueue<IReadOnlyList<string>?> presets = new();

    public int Uploads { get; private set; }

    /// <summary>Gets the variant sizes each stored upload asked for.</summary>
    public IReadOnlyCollection<IReadOnlyList<string>?> AskedPresets => presets.ToArray();

    /// <summary>Gets or sets whether Files makes smaller copies of the images it takes.</summary>
    public bool MakesVariants { get; set; } = true;

    public int Reads { get; private set; }

    /// <summary>Makes the listing throw as an unreachable Files host does.</summary>
    public bool Unreachable { get; set; }

    /// <summary>Puts this tenant behind every Files broker an Editorial host resolves.</summary>
    public void Register(IServiceCollection services)
    {
        services.AddSingleton(this);
        services.AddSingleton<IFileUploadsBroker>(this);
        services.AddSingleton<IFileStoreBroker>(this);
        services.AddSingleton<IFileReferencesBroker>(this);
        services.AddSingleton<IFileUrlsBroker>(this);
    }

    /// <summary>Lists the files an app holds.</summary>
    public IReadOnlyList<FileModel> Of(string appId) => files.Values.Where(file => file.AppId == appId).ToList();

    public static Uri Link(FileId id, int? width, FileDisposition disposition = FileDisposition.Inline) =>
        new($"{Url}f/{id}?w={width}{(disposition == FileDisposition.Attachment ? "&d=attachment" : "")}");

    public FileModel Model(string id) => files[FileId.TryParse(id, out var parsed) ? parsed : default];

    public IReadOnlyCollection<FileReference> ReferencesOf(FileId id) =>
        references.TryGetValue(id, out var bag) ? bag : [];

    public void Corrupt(string sha)
    {
        var file = files.Values.Single(model => model.Sha256 == sha);
        files[file.Id] = file with { Sha256 = new string('0', 64) };
    }

    public void Remove(string sha) =>
        files.TryRemove(
            files.Values.Single(model => model.Sha256 == new string('0', 64) || model.Sha256 == sha).Id,
            out _);

    /// <summary>Holds a file as the migration would leave it: moved, with its reference attached.</summary>
    public FileModel Add(byte[] bytes, string appId, FileReference reference)
    {
        var file = NewModel(bytes, $"{appId}-moved", appId, "image/png");
        files[file.Id] = file;
        contents[file.Id] = bytes;
        references.GetOrAdd(file.Id, _ => []).Add(reference);
        return file;
    }

    public async Task<Result<FileModel>> UploadAsync(
        Stream content,
        UploadSpec spec,
        CancellationToken cancellationToken = default)
    {
        if (spec.IdempotencyKey is { } key && keys.TryGetValue(key, out var first))
            return Result<FileModel>.Ok(files[first]);
        using var buffer = new MemoryStream();
        await content.CopyToAsync(buffer, cancellationToken);
        var file = NewModel(buffer.ToArray(), spec.Name, spec.AppId, spec.ContentType ?? "application/octet-stream");
        files[file.Id] = file;
        contents[file.Id] = buffer.ToArray();
        Uploads++;
        presets.Enqueue(spec.VariantPresets);
        if (spec.IdempotencyKey is { } idempotency)
            keys[idempotency] = file.Id;
        return Result<FileModel>.Ok(file);
    }

    public Task<Result> AttachAsync(FileId id, FileReference reference, CancellationToken cancellationToken = default)
    {
        references.GetOrAdd(id, _ => []).Add(reference);
        return Task.FromResult(Result.Ok());
    }

    public Task<Result<SignedFileUrl>> IssueAsync(
        FileId id,
        UrlSpec spec,
        CancellationToken cancellationToken = default) =>
        Task.FromResult(files.ContainsKey(id)
            ? Result<SignedFileUrl>.Ok(new SignedFileUrl(
                Link(id, spec.Width, spec.Disposition),
                DateTimeOffset.UtcNow + spec.Lifetime))
            : Result<SignedFileUrl>.Fail(AppErrorFactory.NotFound("No such file.")));

    public Task<Result<FileModel>> GetAsync(FileId id, CancellationToken cancellationToken = default) =>
        Task.FromResult(files.TryGetValue(id, out var file)
            ? Result<FileModel>.Ok(file)
            : Result<FileModel>.Fail(AppErrorFactory.NotFound("No such file.")));

    public Task<Result<FilePage>> ListAsync(FileQuery query, CancellationToken cancellationToken = default) =>
        Unreachable
            ? throw new HttpRequestException("No route to the Files host.")
            : Task.FromResult(Result<FilePage>.Ok(new FilePage(
                files.Values.Where(file => query.AppId is null || file.AppId == query.AppId).ToList(),
                null)));

    public Task<Result<FileContent>> OpenImageAsync(
        FileId id,
        string preset,
        CancellationToken cancellationToken = default) =>
        OpenReadAsync(id, cancellationToken: cancellationToken);

    public Task<Result<FileContent>> OpenReadAsync(
        FileId id,
        ByteRange? range = null,
        CancellationToken cancellationToken = default)
    {
        if (!files.TryGetValue(id, out var file) || !contents.TryGetValue(id, out var bytes))
            return Task.FromResult(Result<FileContent>.Fail(AppErrorFactory.NotFound("No such file.")));
        Reads++;
        return Task.FromResult(Result<FileContent>.Ok(new FileContent(
            new MemoryStream(bytes, false),
            file.ContentType,
            bytes.LongLength,
            bytes.LongLength,
            null)));
    }

    public Task<Result<FileModel>> UpdateAsync(
        FileId id,
        FilePatch patch,
        CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task<Result<FileModel>> DeleteAsync(FileId id, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task<Result<FileModel>> RestoreAsync(FileId id, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task<Result> DetachAsync(
        FileId id,
        FileReference reference,
        CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task<Result<IReadOnlyList<FileReference>>> ListAsync(
        FileId id,
        CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task<Result<Uri>> GetPublicUrlAsync(
        FileId id,
        int? width = null,
        CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    private FileModel NewModel(byte[] bytes, string name, string? appId, string contentType) => new()
    {
        Id = FileId.New(),
        TenantId = "ocharo",
        AppId = appId,
        Name = name,
        ContentType = contentType,
        Kind = contentType.StartsWith("image/", StringComparison.Ordinal) ? FileKind.Image : FileKind.Document,
        Size = bytes.LongLength,
        Sha256 = Convert.ToHexStringLower(SHA256.HashData(bytes)),
        Variants = MakesVariants && contentType.StartsWith("image/", StringComparison.Ordinal)
            ? [new FileVariantModel { Width = 480, Height = 720, ContentType = "image/webp", Size = 1 }]
            : [],
        Visibility = FileVisibility.Private,
        State = FileState.Ready,
        CreatedAtUtc = DateTimeOffset.UtcNow,
    };
}
