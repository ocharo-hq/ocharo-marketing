using Npgsql;
using OcharoBlog.Persistence;

namespace OcharoBlog.Tests.Integration;

/// <summary>The trace migration <c>003-story-integrity</c> leaves of each row it corrects.</summary>
public sealed class StoryMigrationWarningTests
{
    [Fact]
    public async Task Apply_ShouldWarnWithTheCountAndKeys_WhenItCorrectsRows()
    {
        var database = await BlogDatabase.CreateAsync();
        try
        {
            await RunAsync(database, "Rollback");
            await RunAsync(
                database,
                $$"""
                INSERT INTO blog.articles (id, slug, topic, status, revision, created_at, updated_at, json)
                SELECT uuidv7(), slug, topic, 'draft', 1, now(), now(),
                    jsonb_build_object('slug', slug, 'language', 'uz', 'translationKey', edition)
                FROM (VALUES
                    ('{{new string('a', 95)}}', 'gone', NULL),
                    ('first', 'gone-too', 'pair'),
                    ('second', 'gone-too', 'pair')) AS story (slug, topic, edition);
                INSERT INTO blog.media_blobs (sha256, file_name, content_type, byte_length, blob_path, stored_at)
                VALUES (repeat('f', 64), repeat('n', 200), 'image/png', 1, '', now());
                """,
                isScript: true);

            var first = await RunAsync(database, "Apply");
            var second = await RunAsync(database, "Apply");

            first.Should().HaveCount(4);
            first[0].Should().Contain("2 deleted topics").And.EndWith("gone, gone-too");
            first[1].Should().ContainAll(new string('a', 95), "shortened to " + new string('a', 90));
            first[2].Should().Contain("1 second editions").And.EndWith("second");
            first[3].Should().Contain("1 images").And.EndWith(new string('f', 64));
            second.Should().BeEmpty();
        }
        finally
        {
            await BlogDatabase.DropAsync(database);
        }
    }

    /// <summary>Runs one direction of the migration, or a script, and returns the warnings it raised.</summary>
    private static async Task<List<string>> RunAsync(string database, string sql, bool isScript = false)
    {
        if (!isScript)
        {
            var name = $"Migrations/003-story-integrity/{sql}.sql";
            await using var stream = typeof(OcharoBlogDbContext).Assembly.GetManifestResourceStream(name)!;
            using var reader = new StreamReader(stream);
            sql = (await reader.ReadToEndAsync()).Replace("{{schema}}", BlogSchema.Name, StringComparison.Ordinal);
        }

        var warnings = new List<string>();
        await using var connection = new NpgsqlConnection(database);
        connection.Notice += (_, notice) =>
        {
            if (notice.Notice.InvariantSeverity == "WARNING") warnings.Add(notice.Notice.MessageText);
        };
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
        return warnings;
    }
}
