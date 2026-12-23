namespace OcharoMarketing.Infrastructure.Import;

/// <summary>Tells whether an earlier release's SQLite store still waits for <c>import-sqlite</c>.</summary>
/// <remarks>While it waits, data routes answer 503 and the workers skip, so the import finds an empty schema.</remarks>
public sealed class SqliteImportGate(SqliteImportSource source, TimeProvider time)
{
    /// <summary>How long one look at the file holds.</summary>
    public static readonly TimeSpan CheckEvery = TimeSpan.FromSeconds(5);

    private readonly Lock gate = new();
    private DateTimeOffset checkedAt = DateTimeOffset.MinValue;
    private bool pending;

    /// <summary>Gets the store's path.</summary>
    public string SourcePath => source.Path;

    /// <summary>Gets whether the store's file still exists, as of the last look at most <see cref="CheckEvery"/>
    /// ago.</summary>
    public bool IsPending
    {
        get
        {
            var now = time.GetUtcNow();
            lock (gate)
            {
                if (checkedAt != DateTimeOffset.MinValue && now - checkedAt < CheckEvery)
                    return pending;
                pending = File.Exists(source.Path);
                checkedAt = now;
                return pending;
            }
        }
    }
}
