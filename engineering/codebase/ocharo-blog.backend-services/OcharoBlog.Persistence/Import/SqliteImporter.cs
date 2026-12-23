using System.Globalization;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Npgsql;
using NpgsqlTypes;
using OcharoBlog.Domain.Blog.Constants;
using WoD.Sdk.Beta.Be.Data.Migrations.Bespoke;

namespace OcharoBlog.Persistence.Import;

/// <summary>Copies an earlier release's SQLite store into the <c>blog</c> schema once, and retires its files.</summary>
/// <remarks>Its checks, exit codes and corrections: <c>engineering/deployment/deployment.md</c>.</remarks>
public sealed class SqliteImporter(NpgsqlDataSource target, TimeProvider time)
{
    private const string LockName = "ocharo-blog:import-sqlite";
    private const string FormerAddresses = "article_slugs";
    private const string Staging = "pg_temp";
    private const string CorrectionScript = "Migrations/003-story-integrity/Apply.sql";
    private const string NothingToImport = "nothing-to-import";
    private static readonly string[] Companions = ["-wal", "-shm", "-journal"];

    /// <summary>Decodes the SQLite era's instants exactly as its EF model encoded them.</summary>
    private static readonly DateTimeOffsetToBinaryConverter BinaryInstants = new();

    /// <summary>Runs the import of the store at <paramref name="sourcePath"/>.</summary>
    /// <param name="sourcePath">The SQLite file the earlier release used.</param>
    /// <param name="dryRun">Whether to roll back after verifying and rename nothing.</param>
    /// <param name="ct">Token to cancel the run.</param>
    public async Task<SqliteImportResult> RunAsync(string sourcePath, bool dryRun, CancellationToken ct)
    {
        var name = Path.GetFileName(sourcePath);
        if (!File.Exists(sourcePath))
            return new(0, NothingToImport, dryRun, name, "No SQLite store at the configured path.", [], []);

        IReadOnlyList<TableRows> source;
        try
        {
            source = ReadSource(sourcePath);
        }
        catch (SourceRefusedException refused)
        {
            return new(1, "refused", dryRun, name, refused.Message, [], []);
        }
        catch (SqliteException exception)
        {
            return new(2, "failed", dryRun, name,
                $"SQLite error {exception.SqliteErrorCode} while reading the store.", [], []);
        }

        var stage = "connecting";
        try
        {
            await using var connection = await target.OpenConnectionAsync(ct);
            await using var transaction = await connection.BeginTransactionAsync(ct);
            stage = "locking";
            await ExecuteAsync(connection, $"SELECT pg_advisory_xact_lock(hashtextextended('{LockName}', 0))", ct);

            stage = "checking the schema";
            if (await MissingTableAsync(connection, ct) is { } missing)
                return new(1, "refused", dryRun, name,
                    $"Table {BlogSchema.Name}.{missing} is missing; run migrate first.", [], []);

            stage = "reading the target";
            var existing = await ReadTablesAsync(connection, BlogSchema.Name, ct);
            if (existing.Any(table => table.Rows.Count > 0))
            {
                var current = Compare(source, existing);
                await transaction.RollbackAsync(ct);
                if (!source.Zip(existing, IsHeld).All(isHeld => isHeld))
                    return new(1, "refused", dryRun, name,
                        "The blog schema holds other rows than the store; nothing was copied.", current, []);
                return dryRun
                    ? new(0, "already-imported", dryRun, name, null, current, [])
                    : Retire(sourcePath, "already-imported", current);
            }

            stage = "checking Identity's ids";
            if (await UnknownIdentityIdsAsync(connection, source, ct) is { } unknown)
            {
                await transaction.RollbackAsync(ct);
                return new(2, "failed", dryRun, name, unknown, [], []);
            }

            foreach (var table in source)
            {
                stage = $"copying {table.Table.Target}";
                await CopyAsync(connection, table, ct);
            }

            stage = "reading the copy back";
            var tables = Compare(source, await ReadTablesAsync(connection, Staging, ct));
            if (!tables.All(table => table.Matches))
            {
                await transaction.RollbackAsync(ct);
                return new(2, "mismatch", dryRun, name,
                    "PostgreSQL read back differs from SQLite; rolled back.", tables, []);
            }

            stage = "correcting the rows";
            var corrections = await CorrectAsync(connection, ct);
            stage = "moving the rows into the schema";
            await PublishAsync(connection, ct);
            stage = "resetting identity sequences";
            await ResetSequencesAsync(connection, ct);
            if (dryRun)
            {
                await transaction.RollbackAsync(ct);
                return new(0, "verified", dryRun, name, null, tables, []) { Corrections = corrections };
            }

            stage = "committing";
            await transaction.CommitAsync(ct);
            return Retire(sourcePath, "imported", tables) with { Corrections = corrections };
        }
        catch (SourceRefusedException refused)
        {
            return new(1, "refused", dryRun, name, refused.Message, [], []);
        }
        catch (PostgresException exception) when (exception is
            { SqlState: PostgresErrorCodes.CheckViolation, ConstraintName: null })
        {
            // The correction script's own refusal, which counts rows and names none.
            return new(2, "failed", dryRun, name, exception.MessageText, [], []);
        }
        catch (PostgresException exception)
        {
            var constraint = exception.ConstraintName is { } broken ? $" ({broken})" : "";
            return new(2, "failed", dryRun, name,
                $"PostgreSQL {exception.SqlState}{constraint} while {stage}; rolled back.", [], []);
        }
        catch (NpgsqlException)
        {
            return new(2, "failed", dryRun, name, $"PostgreSQL could not be reached while {stage}.", [], []);
        }
        catch (JsonException)
        {
            return new(2, "failed", dryRun, name, $"A document is not JSON while {stage}; rolled back.", [], []);
        }
    }

    /// <summary>Renames the store and its companions to their imported names, the store itself last.</summary>
    private SqliteImportResult Retire(string sourcePath, string outcome, IReadOnlyList<SqliteImportTableResult> tables)
    {
        var folder = Path.GetDirectoryName(Path.GetFullPath(sourcePath))!;
        var stamp = time.GetUtcNow().UtcDateTime.ToString("yyyyMMddHHmmss", CultureInfo.InvariantCulture);
        var retired = Path.Combine(folder,
            $"{Path.GetFileNameWithoutExtension(sourcePath)}.imported-{stamp}{Path.GetExtension(sourcePath)}");
        var names = new List<string>();
        try
        {
            foreach (var suffix in Companions.Where(suffix => File.Exists(sourcePath + suffix)))
            {
                File.Move(sourcePath + suffix, retired + suffix);
                names.Add(Path.GetFileName(retired + suffix));
            }
            File.Move(sourcePath, retired);
            names.Insert(0, Path.GetFileName(retired));
        }
        catch (IOException)
        {
            return new(2, outcome, false, Path.GetFileName(sourcePath),
                "The copy committed, but the store could not be renamed; rerun to retire it.", tables, names);
        }
        catch (UnauthorizedAccessException)
        {
            return new(2, outcome, false, Path.GetFileName(sourcePath),
                "The copy committed, but the store may not be renamed here; rerun to retire it.", tables, names);
        }
        return new(0, outcome, false, Path.GetFileName(sourcePath), null, tables, names);
    }

    /// <summary>Reads every listed table of the store, read-only, in one read transaction.</summary>
    private static IReadOnlyList<TableRows> ReadSource(string path)
    {
        var connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = path,
            Mode = SqliteOpenMode.ReadOnly,
            Pooling = false,
        }.ToString();
        using var connection = new SqliteConnection(connectionString);
        connection.Open();
        using var transaction = connection.BeginTransaction(deferred: true);

        var present = Strings(connection, "SELECT name FROM sqlite_master WHERE type = 'table'")
            .Where(table => !table.StartsWith("sqlite_", StringComparison.Ordinal)).ToHashSet(StringComparer.Ordinal);
        foreach (var unknown in present.Where(table => !SqliteImportTables.Ignored.Contains(table)
                     && SqliteImportTables.All.All(known => known.Source != table)))
        {
            if (Count(connection, $"SELECT COUNT(*) FROM {Quote(unknown)}") > 0)
                throw new SourceRefusedException($"The store's table {unknown} holds rows the import does not know.");
        }

        var tables = new List<TableRows>();
        foreach (var table in SqliteImportTables.All)
        {
            if (!present.Contains(table.Source))
            {
                tables.Add(new TableRows(table, []));
                continue;
            }
            var columns = Strings(connection, $"SELECT name FROM pragma_table_info('{table.Source}')")
                .ToHashSet(StringComparer.Ordinal);
            foreach (var extra in columns.Where(column => table.Columns.All(known => known.Source != column)))
            {
                var holding = $"SELECT COUNT(*) FROM {Quote(table.Source)} WHERE {Quote(extra)} IS NOT NULL";
                if (Count(connection, holding) > 0)
                    throw new SourceRefusedException(
                        $"The store's column {table.Source}.{extra} holds values the import does not know.");
            }
            foreach (var column in table.Columns.Where(column =>
                         !columns.Contains(column.Source) && !column.IsNullable))
                throw new SourceRefusedException($"The store's table {table.Source} lacks its column {column.Source}.");

            var read = table.Columns.Select(column => columns.Contains(column.Source) ? Quote(column.Source) : "NULL");
            using var command = connection.CreateCommand();
            command.CommandText = $"SELECT {string.Join(", ", read)} FROM {Quote(table.Source)}";
            using var reader = command.ExecuteReader();
            var rows = new List<object?[]>();
            while (reader.Read())
            {
                var row = new object?[table.Columns.Count];
                for (var index = 0; index < row.Length; index++)
                    row[index] = FromSqlite(reader, index, table, table.Columns[index]);
                rows.Add(row);
            }
            tables.Add(new TableRows(table, rows));
        }
        return tables;
    }

    /// <summary>Reads one SQLite value into its canonical form, refusing a value its column cannot hold.</summary>
    private static object? FromSqlite(SqliteDataReader reader, int index, ImportTable table, ImportColumn column)
    {
        if (reader.IsDBNull(index))
            return column.IsNullable ? null : throw Refused(table, column, "is null");
        var value = reader.GetValue(index);
        switch (column.Kind)
        {
            case ImportColumnKind.Text when value is string text:
                return text;
            case ImportColumnKind.Uuid when value is string text && Guid.TryParse(text, out var id):
                return id.ToString("D");
            case ImportColumnKind.Uuid when value is string text && column.IdentityKey is not null:
                // No id Identity holds: the Identity check counts it before any write.
                return text;
            case ImportColumnKind.Document when value is string document:
                try
                {
                    using var _ = JsonDocument.Parse(document);
                }
                catch (JsonException)
                {
                    throw Refused(table, column, "holds a value that is not JSON");
                }
                return document;
            case ImportColumnKind.Integer when value is long number:
                return number is >= int.MinValue and <= int.MaxValue
                    ? number
                    : throw Refused(table, column, "holds a number beyond a 32-bit integer");
            case ImportColumnKind.BigInteger when value is long number:
                return number;
            case ImportColumnKind.BinaryInstant when value is long binary:
                try
                {
                    return Microseconds(((DateTimeOffset)BinaryInstants.ConvertFromProvider(binary)!).UtcDateTime);
                }
                catch (ArgumentOutOfRangeException)
                {
                    throw Refused(table, column, "holds an instant out of range");
                }
            default:
                throw Refused(table, column, $"holds a {value.GetType().Name} where {column.Kind} belongs");
        }
    }

    /// <summary>Copies one table's rows by binary COPY, keeping every id, to a temporary table of its name.</summary>
    /// <remarks>It holds the copied columns and their key alone: no constraint meets an uncorrected row.</remarks>
    private static async Task CopyAsync(NpgsqlConnection connection, TableRows table, CancellationToken ct)
    {
        var columns = Columns(table.Table);
        var key = string.Join(", ", table.Table.Columns.Take(table.Table.KeyCount).Select(column => column.Target));
        await ExecuteAsync(connection, $"CREATE TEMP TABLE {table.Table.Target} AS "
            + $"SELECT {columns} FROM {BlogSchema.Name}.{table.Table.Target} WITH NO DATA; "
            + $"ALTER TABLE {Staging}.{table.Table.Target} ADD PRIMARY KEY ({key})", ct);
        if (table.Rows.Count == 0)
            return;
        await using var copy = await connection.BeginBinaryImportAsync(
            $"COPY {Staging}.{table.Table.Target} ({columns}) FROM STDIN (FORMAT BINARY)", ct);
        foreach (var row in table.Rows)
        {
            await copy.StartRowAsync(ct);
            for (var index = 0; index < row.Length; index++)
            {
                var task = (row[index], table.Table.Columns[index].Kind) switch
                {
                    (null, _) => copy.WriteNullAsync(ct),
                    (string text, ImportColumnKind.Document) => copy.WriteAsync(text, NpgsqlDbType.Jsonb, ct),
                    (string text, ImportColumnKind.Uuid) => copy.WriteAsync(Guid.Parse(text), NpgsqlDbType.Uuid, ct),
                    (string text, _) => copy.WriteAsync(text, NpgsqlDbType.Text, ct),
                    (long number, ImportColumnKind.Integer) => copy.WriteAsync((int)number, NpgsqlDbType.Integer, ct),
                    (long number, ImportColumnKind.BigInteger) => copy.WriteAsync(number, NpgsqlDbType.Bigint, ct),
                    (long micros, _) => copy.WriteAsync(Instant(micros), NpgsqlDbType.TimestampTz, ct),
                    _ => throw new InvalidOperationException("A value holds no copyable form."),
                };
                await task;
            }
        }
        await copy.CompleteAsync(ct);
    }

    /// <summary>Runs <c>003-story-integrity</c> over the temporary tables and returns the warnings it raised.</summary>
    private static async Task<IReadOnlyList<string>> CorrectAsync(NpgsqlConnection connection, CancellationToken ct)
    {
        await using var script = typeof(SqliteImporter).Assembly.GetManifestResourceStream(CorrectionScript)
            ?? throw new InvalidOperationException($"{CorrectionScript} is not embedded.");
        using var reader = new StreamReader(script);
        var sql = await reader.ReadToEndAsync(ct);

        var warnings = new List<string>();
        void Keep(object sender, NpgsqlNoticeEventArgs notice)
        {
            if (notice.Notice.InvariantSeverity == "WARNING") warnings.Add(notice.Notice.MessageText);
        }

        connection.Notice += Keep;
        try
        {
            await ExecuteAsync(
                connection,
                sql.Replace(MigrationConstants.SchemaPlaceholder, Staging, StringComparison.Ordinal),
                ct);
        }
        finally
        {
            connection.Notice -= Keep;
        }

        return warnings;
    }

    /// <summary>Moves the corrected rows and the former addresses into the schema, and drops what it staged.</summary>
    private static async Task PublishAsync(NpgsqlConnection connection, CancellationToken ct)
    {
        var tables = SqliteImportTables.All.Select(table => (Name: table.Target, Columns: Columns(table)))
            .Append((Name: FormerAddresses, Columns: "slug, article_id, replaced_at"))
            .ToList();
        foreach (var (table, columns) in tables)
            await ExecuteAsync(
                connection,
                $"INSERT INTO {BlogSchema.Name}.{table} ({columns}) SELECT {columns} FROM {Staging}.{table}",
                ct);
        await ExecuteAsync(
            connection,
            $"DROP TABLE {string.Join(", ", tables.Select(table => $"{Staging}.{table.Name}"))}; "
                + $"DROP FUNCTION {Staging}.adopt_earlier_renames()",
            ct);
    }

    private static string Columns(ImportTable table) =>
        string.Join(", ", table.Columns.Select(column => column.Target));

    /// <summary>Moves each identity column's sequence past the rows the copy kept, so the next insert never
    /// collides.</summary>
    private static async Task ResetSequencesAsync(NpgsqlConnection connection, CancellationToken ct)
    {
        var identities = new List<(string Table, string Column)>();
        await using (var command = new NpgsqlCommand(
            "SELECT table_name, column_name FROM information_schema.columns "
            + "WHERE table_schema = $1 AND is_identity = 'YES' AND table_name = ANY($2)", connection))
        {
            command.Parameters.Add(new NpgsqlParameter { Value = BlogSchema.Name });
            command.Parameters.Add(new NpgsqlParameter
            {
                Value = SqliteImportTables.All.Select(t => t.Target).ToArray(),
            });
            await using var reader = await command.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct))
                identities.Add((reader.GetString(0), reader.GetString(1)));
        }
        foreach (var (table, column) in identities)
        {
            var qualified = $"{BlogSchema.Name}.{table}";
            await ExecuteAsync(connection, $"SELECT setval(pg_get_serial_sequence('{qualified}', '{column}'), "
                + $"COALESCE(MAX({column}), 0) + 1, false) FROM {qualified}", ct);
        }
    }

    /// <summary>Counts, for each column keyed into Identity, the store's rows whose id the table its foreign key names
    /// does not hold; null when every id is Identity's, else a reason naming each such column and its count.</summary>
    private static async Task<string?> UnknownIdentityIdsAsync(
        NpgsqlConnection connection, IReadOnlyList<TableRows> source, CancellationToken ct)
    {
        var unknown = new List<string>();
        foreach (var table in source.Where(table => table.Rows.Count > 0))
        {
            for (var index = 0; index < table.Table.Columns.Count; index++)
            {
                if (table.Table.Columns[index].IdentityKey is not { } foreignKey)
                    continue;
                var values = table.Rows.Select(row => row[index]).OfType<string>().ToList();
                var ids = values.Select(value => Guid.TryParse(value, out var id) ? id : (Guid?)null).ToList();
                var missing = (long)ids.Count(id => id is null);

                await using var referenced = new NpgsqlCommand(
                    "SELECT confrelid::regclass::text FROM pg_constraint "
                    + "WHERE conrelid = $1::regclass AND conname = $2",
                    connection);
                referenced.Parameters.Add(new NpgsqlParameter { Value = $"{BlogSchema.Name}.{table.Table.Target}" });
                referenced.Parameters.Add(new NpgsqlParameter { Value = foreignKey });
                if (await referenced.ExecuteScalarAsync(ct) is not string identityTable)
                    throw new SourceRefusedException($"Foreign key {foreignKey} is missing; run migrate first.");

                await using var count = new NpgsqlCommand(
                    $"SELECT count(*) FROM unnest($1::uuid[]) AS stored(id) WHERE NOT EXISTS "
                    + $"(SELECT 1 FROM {identityTable} AS held WHERE held.id = stored.id)", connection);
                count.Parameters.Add(new NpgsqlParameter { Value = ids.OfType<Guid>().ToArray() });
                missing += (long)(await count.ExecuteScalarAsync(ct))!;
                if (missing > 0)
                    unknown.Add($"{table.Table.Target}.{table.Table.Columns[index].Target}: {missing} "
                        + (missing == 1 ? "row" : "rows"));
            }
        }
        return unknown.Count == 0
            ? null
            : $"Identity holds no such organization or person for {string.Join(", ", unknown)}; nothing was copied.";
    }

    /// <summary>Names the first table the import fills that the schema lacks, or null.</summary>
    private static async Task<string?> MissingTableAsync(NpgsqlConnection connection, CancellationToken ct)
    {
        foreach (var table in SqliteImportTables.All.Select(table => table.Target).Append(FormerAddresses))
        {
            await using var command = new NpgsqlCommand("SELECT to_regclass($1) IS NULL", connection);
            command.Parameters.Add(new NpgsqlParameter { Value = $"{BlogSchema.Name}.{table}" });
            if (await command.ExecuteScalarAsync(ct) is true)
                return table;
        }
        return null;
    }

    /// <summary>Reads every listed table of <paramref name="schema"/> from PostgreSQL in canonical form.</summary>
    private static async Task<IReadOnlyList<TableRows>> ReadTablesAsync(
        NpgsqlConnection connection, string schema, CancellationToken ct)
    {
        var tables = new List<TableRows>();
        foreach (var table in SqliteImportTables.All)
        {
            await using var command = new NpgsqlCommand(
                $"SELECT {Columns(table)} FROM {schema}.{table.Target}", connection);
            await using var reader = await command.ExecuteReaderAsync(ct);
            var rows = new List<object?[]>();
            while (await reader.ReadAsync(ct))
            {
                var row = new object?[table.Columns.Count];
                for (var index = 0; index < row.Length; index++)
                    row[index] = await reader.IsDBNullAsync(index, ct) ? null : table.Columns[index].Kind switch
                    {
                        ImportColumnKind.Integer => (long)reader.GetInt32(index),
                        ImportColumnKind.BigInteger => reader.GetInt64(index),
                        ImportColumnKind.Uuid => reader.GetGuid(index).ToString("D"),
                        ImportColumnKind.BinaryInstant => Microseconds(reader.GetFieldValue<DateTime>(index)),
                        _ => reader.GetString(index),
                    };
                rows.Add(row);
            }
            tables.Add(new TableRows(table, rows));
        }
        return tables;
    }

    /// <summary>Hashes the store's tables and PostgreSQL's, table by table.</summary>
    private static IReadOnlyList<SqliteImportTableResult> Compare(
        IReadOnlyList<TableRows> source, IReadOnlyList<TableRows> target) =>
        source.Zip(target, (from, to) =>
        {
            var (stored, copied) = (ImportDigest.Of(from.Table, from.Rows), ImportDigest.Of(to.Table, to.Rows));
            return new SqliteImportTableResult(
                from.Table.Target, stored.Rows, stored.Sha256, copied.Rows, copied.Sha256);
        }).ToArray();

    /// <summary>Whether the target holds each row of the store's table, as it was or as a correction left it.</summary>
    /// <remarks>A corrected row has a later revision; an edit after the import shows in the story's history.</remarks>
    private static bool IsHeld(TableRows source, TableRows target)
    {
        var table = source.Table;
        var revision = table.Target is "articles" or "site_settings" ? table.IndexOf("revision") : -1;
        var fileName = table.Target == "media_blobs" ? table.IndexOf("file_name") : -1;
        var held = target.Rows.ToDictionary(row => row[0]!);
        return source.Rows.All(row => held.TryGetValue(row[0]!, out var kept)
            && (IsSame(row, kept)
                || (revision >= 0 && (long)kept[revision]! > (long)row[revision]!)
                || (fileName >= 0 && ((string)row[fileName]!).Length > KeyBounds.FileNameMaxLength
                    && IsSame([.. row.Select((value, index) => index == fileName ? kept[index] : value)], kept))));

        bool IsSame(object?[] left, object?[] right) =>
            ImportDigest.Of(table, [left]) == ImportDigest.Of(table, [right]);
    }

    private static long Microseconds(DateTime utc) =>
        (long)Math.Floor(
            (utc.ToUniversalTime().Ticks - DateTime.UnixEpoch.Ticks) / (decimal)TimeSpan.TicksPerMicrosecond);

    private static DateTime Instant(long microseconds) =>
        DateTime.UnixEpoch.AddTicks(microseconds * TimeSpan.TicksPerMicrosecond);

    private static async Task ExecuteAsync(NpgsqlConnection connection, string sql, CancellationToken ct)
    {
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync(ct);
    }

    private static List<string> Strings(SqliteConnection connection, string sql)
    {
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        using var reader = command.ExecuteReader();
        var values = new List<string>();
        while (reader.Read())
            values.Add(reader.GetString(0));
        return values;
    }

    private static long Count(SqliteConnection connection, string sql)
    {
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        return (long)command.ExecuteScalar()!;
    }

    private static string Quote(string identifier) =>
        $"\"{identifier.Replace("\"", "\"\"", StringComparison.Ordinal)}\"";

    private static SourceRefusedException Refused(ImportTable table, ImportColumn column, string problem) =>
        new($"The store's column {table.Source}.{column.Source} {problem}.");

    /// <summary>One table as the store or PostgreSQL holds it, each value in canonical form.</summary>
    private sealed record TableRows(ImportTable Table, IReadOnlyList<object?[]> Rows);

    /// <summary>Stops the run before any write: the store holds what the import cannot copy faithfully, or the target
    /// lacks what <c>migrate</c> makes.</summary>
    private sealed class SourceRefusedException(string message) : Exception(message);
}
