namespace OcharoMarketing.Persistence.Import;

/// <summary>What one <c>import-sqlite</c> run did: the <c>import-result</c> line's content.</summary>
/// <param name="Exit">The exit code: 0 done or nothing to do, 1 refused before any write, 2 rolled back.</param>
/// <param name="Outcome">One word for the result, such as <c>imported</c>, <c>refused</c> or <c>mismatch</c>.</param>
/// <param name="DryRun">Whether the run rolled back by request and renamed nothing.</param>
/// <param name="Source">The SQLite file's name, without its folder.</param>
/// <param name="Reason">Why a run refused or failed; never row data or a secret.</param>
/// <param name="Tables">Each copied table's counts and hashes, from SQLite and from PostgreSQL read back.</param>
/// <param name="Retired">The names the store's files took once the copy committed.</param>
public sealed record SqliteImportResult(
    int Exit,
    string Outcome,
    bool DryRun,
    string? Source,
    string? Reason,
    IReadOnlyList<SqliteImportTableResult> Tables,
    IReadOnlyList<string> Retired)
{
    /// <summary>What the repair of the copied plans changed, in counts; none when nothing did.</summary>
    public string? Repairs { get; init; }
}
