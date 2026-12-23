using System.IO.Compression;
using System.Text;

namespace OcharoBlog.Application.Blog.Site;

/// <summary>Represents a static copy written to a temporary file, deleted once its last reader closes it.</summary>
internal sealed class SiteArchive : IAsyncDisposable
{
    /// <summary>Holds how many files are read at once.</summary>
    private const int ParallelReads = 4;

    private readonly FileStream file;
    private readonly ZipArchive zip;
    private readonly SemaphoreSlim writing = new(1, 1);
    private bool isCompleted;

    /// <summary>Creates an empty archive.</summary>
    public SiteArchive()
    {
        file = new FileStream(
            Path.Combine(Path.GetTempPath(), $"ocharo-export-{Guid.NewGuid():N}.zip"),
            new FileStreamOptions
            {
                Mode = FileMode.CreateNew,
                Access = FileAccess.ReadWrite,
                Options = FileOptions.DeleteOnClose | FileOptions.Asynchronous,
            });
        zip = new ZipArchive(file, ZipArchiveMode.Create, leaveOpen: true);
    }

    /// <summary>Adds a text file.</summary>
    /// <param name="name">The entry's name.</param>
    /// <param name="text">The text, written as UTF-8 without a mark.</param>
    /// <param name="ct">The cancellation token.</param>
    public async Task AddTextAsync(string name, string text, CancellationToken ct)
    {
        using var content = new MemoryStream(Encoding.UTF8.GetBytes(text), false);
        await AddAsync(name, content, CompressionLevel.Optimal, ct);
    }

    /// <summary>Adds files that are compressed already, reading a few at once; stops at one that is gone.</summary>
    /// <typeparam name="T">What names a file's source.</typeparam>
    /// <param name="files">Each entry's name with its source.</param>
    /// <param name="read">Opens a source; none when its bytes are gone.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The source that is gone; none when every file was added.</returns>
    public async Task<T?> AddFilesAsync<T>(
        IEnumerable<KeyValuePair<string, T>> files,
        Func<T, CancellationToken, Task<Stream?>> read,
        CancellationToken ct)
        where T : class
    {
        T? missing = null;
        var options = new ParallelOptions { MaxDegreeOfParallelism = ParallelReads, CancellationToken = ct };
        await Parallel.ForEachAsync(files, options, async (entry, token) =>
        {
            if (Volatile.Read(ref missing) is not null) return;
            if (await read(entry.Value, token) is not { } content)
            {
                Volatile.Write(ref missing, entry.Value);
                return;
            }

            await using (content) await AddAsync(entry.Key, content, CompressionLevel.NoCompression, token);
        });
        return missing;
    }

    /// <summary>Finishes the archive and hands over its bytes; closing them deletes the file.</summary>
    public async Task<Stream> CompleteAsync()
    {
        await zip.DisposeAsync();
        isCompleted = true;
        file.Position = 0;
        return file;
    }

    /// <summary>Deletes an archive that was not finished.</summary>
    public async ValueTask DisposeAsync()
    {
        writing.Dispose();
        if (isCompleted) return;

        await zip.DisposeAsync();
        await file.DisposeAsync();
    }

    private async Task AddAsync(string name, Stream content, CompressionLevel level, CancellationToken ct)
    {
        await writing.WaitAsync(ct);
        try
        {
            await using var entry = await zip.CreateEntry(name, level).OpenAsync(ct);
            await content.CopyToAsync(entry, ct);
        }
        finally
        {
            writing.Release();
        }
    }
}
