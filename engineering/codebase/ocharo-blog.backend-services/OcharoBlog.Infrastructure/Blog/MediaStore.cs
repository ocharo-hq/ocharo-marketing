using System.Globalization;
using System.Security.Cryptography;
using Microsoft.Extensions.Options;
using OcharoBlog.Application.Blog.Errors;
using OcharoBlog.Application.Blog.Repositories;
using OcharoBlog.Application.Blog.Services;
using OcharoBlog.Domain.Blog;
using OcharoBlog.Domain.Blog.Constants;
using WoD.Sdk.Beta.Be.Foundation.Results;
using WoD.Sdk.Beta.Be.Media.BackgroundRemoval;
using WoD.Sdk.Beta.Be.Storage.Core;

namespace OcharoBlog.Infrastructure.Blog;

/// <summary>Preserves validated original bytes and creates upright alpha-preserving web renditions through the SDK, in
/// the local blob folder. It serves a run with no WoD Files (<c>Files:BaseUrl</c> unset), and
/// <see cref="FilesMediaStore"/>
/// reads through it the files stored before Files until the migration fills their ids.</summary>
public sealed class MediaStore(
    IBlogRepository repository, IBlobRepository blobs, IOptions<BlogOptions> options, TimeProvider time,
    MediaRenditions renditions)
    : IMediaStore
{
    public Task<Result<MediaBlobRecord>> StoreAsync(byte[] bytes,string fileName,CancellationToken ct)=>
        StoreCoreAsync(bytes,fileName,null,ct);
    public Task<Result<MediaBlobRecord>> StoreEditedAsync(
        byte[] bytes,
        string fileName,
        MediaEditRecord edit,
        CancellationToken ct)=>
        StoreCoreAsync(bytes,fileName,edit,ct);

    private async Task<Result<MediaBlobRecord>> StoreCoreAsync(
        byte[] bytes,
        string fileName,
        MediaEditRecord? edit,
        CancellationToken ct)
    {
        if(MediaInput.Check(bytes,edit,options.Value.MaximumImageBytes).IsFailure(out var error,out var image))
            return Result<MediaBlobRecord>.Fail(error);
        var (info,sha)=image;
        if(await repository.FindMediaAsync(sha,ct) is {} existing)
        {
            if(edit is not null)await repository.SaveMediaWithEditAsync(existing,edit,ct);
            return Result<MediaBlobRecord>.Ok(existing);
        }
        var path=$"media/{sha[..2]}/{sha}";
        await renditions.AddWidestAsync(sha,bytes,ct);
        await using(var input=new MemoryStream(bytes,false))await blobs.SaveAsync(path,input,info.ContentType,ct);
        var record=new MediaBlobRecord{Sha256=sha,FileName=MediaInput.SafeName(fileName),
            ContentType=info.ContentType,ByteLength=bytes.LongLength,BlobPath=path,
            PreviewPath=MediaRenditions.WidestPath(sha),
            Width=info.Width,Height=info.Height,StoredAt=time.GetUtcNow()};
        if(edit is null)await repository.SaveMediaAsync(record,ct);
        else await repository.SaveMediaWithEditAsync(record,edit,ct);
        return Result<MediaBlobRecord>.Ok(record);
    }

    public async Task<MediaContent?> OpenAsync(string sha256, int? width, CancellationToken ct)
    {
        if (!MediaInput.IsSha256(sha256)) return null;
        if (await repository.FindMediaAsync(sha256, ct) is not { } record) return null;
        return await ReadAsync(record, width, ct) is { } content
            ? new MediaContent(record, MediaInput.ServedType(record, width), null, content)
            : null;
    }

    /// <summary>Reads a file from the local blob folder; a copy no upload wrote is made from the original.</summary>
    public async Task<Stream?> ReadAsync(MediaBlobRecord record, int? width, CancellationToken ct)
    {
        if (string.IsNullOrEmpty(record.BlobPath)) return null;
        return width is { } asked
            ? await renditions.OpenAsync(record.Sha256, asked, token => blobs.OpenReadAsync(record.BlobPath, token), ct)
            : await blobs.OpenReadAsync(record.BlobPath, ct);
    }

    /// <summary>A run without WoD Files has no file to reference, so the caller copies the bytes.</summary>
    public Task<MediaBlobRecord?> ReferenceAsync(string sha256,string fileId,string fileName,CancellationToken ct)=>
        Task.FromResult<MediaBlobRecord?>(null);
}

/// <summary>The checks and renditions every stored image gets, whichever store keeps it.</summary>
internal static class MediaInput
{
    /// <summary>Validates an image and, for an edited derivative, its receipt; returns its raster facts and
    /// SHA-256.</summary>
    public static Result<(RasterImageInfo Info,string Sha256)> Check(
        byte[] bytes,
        MediaEditRecord? edit,
        long maximumImageBytes)
    {
        if(bytes.Length==0||bytes.LongLength>maximumImageBytes)
            return Result<(RasterImageInfo Info,string Sha256)>.Fail(BlogErrors.TooLarge(
                $"Choose a non-empty image up to {Size(maximumImageBytes)}."));
        RasterImageInfo info;
        try{info=RasterImageGuard.Validate(bytes,(int)maximumImageBytes);}
        catch(BackgroundRemovalException e)
        {
            return Result<(RasterImageInfo Info,string Sha256)>.Fail(BlogErrors.Invalid(e.Message));
        }
        var sha=Convert.ToHexStringLower(SHA256.HashData(bytes));
        if(edit is not null&&edit.Sha256!=sha)
            return Result<(RasterImageInfo Info,string Sha256)>.Fail(BlogErrors.Invalid(
                "Edited image does not match its receipt."));
        return Result<(RasterImageInfo Info,string Sha256)>.Ok((info,sha));
    }

    /// <summary>Tells whether a route value is a lowercase SHA-256, the only key a stored file has.</summary>
    public static bool IsSha256(string value) =>
        value.Length == KeyBounds.Sha256Length && value.All(char.IsAsciiHexDigitLower);

    /// <summary>The preview width the options ask, kept within 1 and <see cref="MediaPreview.WidestWidth"/>.</summary>
    public static int PreviewSize(BlogOptions options)=>Math.Clamp(options.PreviewSize,1,MediaPreview.WidestWidth);

    /// <summary>The type the bytes carry: the original's own, or WebP for a copy.</summary>
    public static string ServedType(MediaBlobRecord record, int? width)
    {
        return width is null ? record.ContentType : "image/webp";
    }

    /// <summary>A byte limit as a person reads it: <c>20 MiB</c>, or <c>500 KiB</c> below one MiB.</summary>
    private static string Size(long bytes)
    {
        const double Kibi = 1024;
        return bytes >= Kibi * Kibi
            ? string.Create(CultureInfo.InvariantCulture, $"{bytes / Kibi / Kibi:0.##} MiB")
            : string.Create(CultureInfo.InvariantCulture, $"{bytes / Kibi:0.##} KiB");
    }

    /// <summary>The display name an upload keeps: its own file name when short and printable, else
    /// <c>image</c>.</summary>
    public static string SafeName(string fileName)
    {
        var name=Path.GetFileName(fileName.Replace('\\','/'));
        return name is {Length:>0 and <=KeyBounds.FileNameMaxLength}&&!name.Any(char.IsControl)?name:"image";
    }

    /// <summary>The file extension Files checks the type against.</summary>
    public static string Extension(string contentType)=>contentType switch
    {
        "image/png"=>"png",
        "image/jpeg"=>"jpg",
        _=>"webp",
    };
}
