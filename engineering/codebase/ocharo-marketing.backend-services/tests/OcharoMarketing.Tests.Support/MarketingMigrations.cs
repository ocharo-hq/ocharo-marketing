using Npgsql;
using OcharoMarketing.Persistence;
using WoD.Sdk.Beta.Be.Data.Migrations.Bespoke.Parsers;

namespace OcharoMarketing.Tests.Support;

/// <summary>Moves a test's database between levels, by the <c>migrate</c> verb or by one file run alone.</summary>
internal static class MarketingMigrations
{
    /// <summary>Applies every pending file, as a deploy does.</summary>
    public static Task<(int Exit, string Output, string Error)> ApplyAsync(string connectionString) =>
        MarketingPostgres.RunVerbAsync(Settings(connectionString), "migrate");

    /// <summary>Rolls the set back to a level, as an operator does.</summary>
    public static async Task RollBackAsync(string connectionString, int level)
    {
        var database = new NpgsqlConnectionStringBuilder(connectionString).Database!;
        var (exit, output, error) = await MarketingPostgres.RunVerbAsync(Settings(connectionString),
            "migrate", "rollback", "--set", MarketingSchema.MigrationSet, "--to", $"{level}", "--confirm", database);
        if (exit != 0)
            throw new InvalidOperationException($"rollback exited {exit}: {output} {error}");
    }

    /// <summary>Runs one embedded file statement by statement, past the history, to prove it repeats.</summary>
    /// <param name="connectionString">The database.</param>
    /// <param name="file">The file, such as <c>001-marketing/Apply.sql</c>.</param>
    public static async Task RunFileAsync(string connectionString, string file)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        foreach (var statement in await ReadStatementsAsync(file))
        {
            await using var command = new NpgsqlCommand(statement, connection);
            await command.ExecuteNonQueryAsync();
        }
    }

    /// <summary>Reads one embedded file as the statements the runner sends alone.</summary>
    /// <param name="file">The file, such as <c>001-marketing/Apply.sql</c>.</param>
    public static async Task<IReadOnlyList<string>> ReadStatementsAsync(string file)
    {
        await using var resource = typeof(MarketingSchema).Assembly.GetManifestResourceStream("Migrations/" + file)
            ?? throw new InvalidOperationException($"No migration file {file} is embedded.");
        using var reader = new StreamReader(resource);
        var sql = (await reader.ReadToEndAsync())
            .Replace("{{schema}}", MarketingSchema.Name, StringComparison.Ordinal);
        return [.. new SqlStatementParser().Parse(sql)];
    }

    private static Dictionary<string, string?> Settings(string connectionString)
    {
        var settings = MarketingTestIdentity.Settings();
        settings["Migrations:ConnectionString"] = connectionString;
        return settings;
    }
}
