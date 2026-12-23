namespace OcharoMarketing.Persistence.Import;

/// <summary>One copied column: its SQLite name, its PostgreSQL name and kind, and whether it may be null.</summary>
/// <param name="Source">The column in the SQLite store.</param>
/// <param name="Target">The column in the <c>marketing</c> schema.</param>
/// <param name="Kind">How each side holds it.</param>
/// <param name="IsNullable">Whether a row may leave it null; a nullable column an older store lacks reads null.</param>
/// <param name="Expression">The SQLite expression that yields it, when the store keeps no such column.</param>
public sealed record ImportColumn(
    string Source, string Target, ImportColumnType Kind, bool IsNullable = false, string? Expression = null);
