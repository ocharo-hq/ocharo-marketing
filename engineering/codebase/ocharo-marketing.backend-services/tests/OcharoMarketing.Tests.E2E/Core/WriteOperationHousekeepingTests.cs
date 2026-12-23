using System.Globalization;
using AwesomeAssertions;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Npgsql;
using OcharoMarketing.Api.Configurations;
using OcharoMarketing.Tests.Support;
using WoD.Sdk.Beta.Be.Jobs.Core.BackgroundServices;
using WoD.Sdk.Beta.Be.Testing;
using Xunit;

namespace OcharoMarketing.Tests.E2E.Core;

/// <summary>The host forgets a finished write after 30 days, and never one whose outcome is open.</summary>
public sealed class WriteOperationHousekeepingTests : IAsyncLifetime
{
    private readonly string root = Path.Combine(
        Path.GetTempPath(), "ocharo-housekeeping", Guid.NewGuid().ToString("N"));

    private string database = "";

    public async Task InitializeAsync()
    {
        Directory.CreateDirectory(root);
        database = await MarketingPostgres.CreateDatabaseAsync();
    }

    public async Task DisposeAsync()
    {
        await MarketingPostgres.DropDatabaseAsync(database);
        Directory.Delete(root, true);
    }

    [Fact]
    public async Task Host_ShouldDeleteOnlyFinishedWritesOlderThan30Days()
    {
        await TextAsync(
            """
            INSERT INTO marketing.write_operations
                (organization_id, id, type, fingerprint, status, result_json, started_at)
            SELECT gen_random_uuid(), gen_random_uuid(), 'text-assist', status || ' ' || days, status,
                CASE status WHEN 'completed' THEN '{"text":"A suggestion"}'::JSONB END,
                now() - make_interval(days => days)
            FROM unnest(ARRAY['completed', 'running', 'unknown']) AS status, unnest(ARRAY[29, 31]) AS days
            """);
        await using var services = Services();
        using var job = services.GetServices<IHostedService>()
            .OfType<PeriodicJobBackgroundService>()
            .Single(service => service.Name == "marketing-write-operations");

        await job.StartAsync(default);

        var kept = await PollingExtensions.UntilAsync(
            () => TextAsync(
                "SELECT string_agg(fingerprint, ', ' ORDER BY fingerprint) FROM marketing.write_operations"),
            rows => !rows.Contains("completed 31"),
            TimeSpan.FromSeconds(20),
            TimeSpan.FromMilliseconds(50));
        await job.StopAsync(default);
        kept.Should().Be("completed 29, running 29, running 31, unknown 29, unknown 31");
    }

    /// <summary>The host's own composition, with nothing started.</summary>
    private ServiceProvider Services()
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            ApplicationName = typeof(HostConfiguration).Assembly.GetName().Name,
            ContentRootPath = root,
            EnvironmentName = "Testing",
        });
        builder.Configuration.Sources.Clear();
        var settings = MarketingTestIdentity.Settings();
        settings["DatabaseSettings:ConnectionString"] = database;
        settings["Marketing:DataDirectory"] = root;
        builder.Configuration.AddInMemoryCollection(settings);
        builder.Configure();
        return builder.Services.BuildServiceProvider();
    }

    private async Task<string> TextAsync(string sql)
    {
        await using var connection = new NpgsqlConnection(database);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        return Convert.ToString(await command.ExecuteScalarAsync(), CultureInfo.InvariantCulture) ?? "";
    }
}
