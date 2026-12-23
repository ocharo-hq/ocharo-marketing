namespace OcharoMarketing.Persistence.Import;

/// <summary>One table's digests on both sides.</summary>
/// <param name="Table">The table in the <c>marketing</c> schema.</param>
/// <param name="SourceRows">The rows SQLite holds.</param>
/// <param name="SourceSha256">The SHA-256 over SQLite's rows in canonical form.</param>
/// <param name="TargetRows">The rows PostgreSQL holds, read back in the import's transaction.</param>
/// <param name="TargetSha256">The SHA-256 over PostgreSQL's rows in the same canonical form.</param>
public sealed record SqliteImportTableResult(
    string Table, int SourceRows, string SourceSha256, int TargetRows, string TargetSha256)
{
    /// <summary>Whether both sides hold the same rows.</summary>
    public bool Matches => SourceRows == TargetRows && SourceSha256 == TargetSha256;
}
