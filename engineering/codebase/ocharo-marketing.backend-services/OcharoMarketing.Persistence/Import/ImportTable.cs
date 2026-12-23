namespace OcharoMarketing.Persistence.Import;

/// <summary>One copied table, its columns in order and the key its rows sort by before hashing.</summary>
/// <param name="Source">The table in the SQLite store.</param>
/// <param name="Target">The table in the <c>marketing</c> schema.</param>
/// <param name="Columns">Every column the EF model maps, in the order the import copies them.</param>
/// <param name="KeyCount">How many leading columns form the primary key.</param>
/// <param name="From">The SQLite <c>FROM</c> clause picking its rows, when they are not the whole table.</param>
public sealed record ImportTable(
    string Source, string Target, IReadOnlyList<ImportColumn> Columns, int KeyCount = 1, string? From = null);
