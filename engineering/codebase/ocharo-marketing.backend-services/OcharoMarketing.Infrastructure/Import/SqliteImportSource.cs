namespace OcharoMarketing.Infrastructure.Import;

/// <summary>Names the SQLite store an earlier release kept.</summary>
/// <param name="Path">The store's full path.</param>
public sealed record SqliteImportSource(string Path);
