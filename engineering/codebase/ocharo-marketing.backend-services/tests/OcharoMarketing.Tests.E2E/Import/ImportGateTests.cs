using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using Npgsql;
using OcharoMarketing.Infrastructure.Assets.BackgroundServices;
using OcharoMarketing.Infrastructure.Automation.Services;
using OcharoMarketing.Infrastructure.Core.BackgroundServices;
using OcharoMarketing.Infrastructure.Import;
using OcharoMarketing.Persistence.Import;
using Xunit;
using static OcharoMarketing.Tests.Support.MarketingTestIdentity;

namespace OcharoMarketing.Tests.E2E.Import;

/// <summary>Covers the wait for <c>import-sqlite</c>: until it ran, nothing writes into the schema.</summary>
public sealed class ImportGateTests : IAsyncLifetime
{
    private readonly string root =
        Path.Combine(Path.GetTempPath(), "ocharo-marketing-gate", Guid.NewGuid().ToString("N"));

    public Task InitializeAsync()
    {
        Directory.CreateDirectory(root);
        return Task.CompletedTask;
    }

    public Task DisposeAsync()
    {
        try { Directory.Delete(root, true); } catch (IOException) { }
        return Task.CompletedTask;
    }

    [Fact]
    public async Task DataRoutes_ShouldReturn503ImportPending_WhenTheStoreAwaitsImport()
    {
        await File.WriteAllBytesAsync(Path.Combine(root, "marketing.db"), []);
        await using var host = await MarketingHost.CreateAsync(new Dictionary<string, string?>(), root: root);
        using var anonymous = host.Client();
        using var member = await SignedIn(host.Factory, Owner);

        using var workspace = await member.GetAsync("/api/marketing/workspace");
        using var inquiry = await anonymous.PostAsJsonAsync("/api/public/inquiries", new { name = "Reader" });

        foreach (var response in new[] { workspace, inquiry })
        {
            response.StatusCode.Should().Be(HttpStatusCode.ServiceUnavailable);
            (await CodeAsync(response)).Should().Be("import_pending");
        }
        foreach (var path in new[] { "/health", "/api/system/status", "/api/runtime-config" })
            ((await anonymous.GetAsync(path)).StatusCode).Should().Be(HttpStatusCode.OK);
        ((await member.GetAsync("/api/identity/session")).StatusCode).Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Writers_ShouldLeaveTheSchemaEmpty_WhenTheStoreAwaitsImport()
    {
        await File.WriteAllBytesAsync(Path.Combine(root, "marketing.db"), []);
        await using var host = await MarketingHost.CreateAsync(new Dictionary<string, string?>(), root: root);
        var services = host.Factory.Services;

        await ActivatorUtilities.CreateInstance<SeedImportBackgroundService>(services).StartAsync(default);
        await ActivatorUtilities.CreateInstance<FilesBackfillBackgroundService>(services).StartAsync(default);
        using (var scope = services.CreateScope())
            await scope.ServiceProvider.GetRequiredService<AutomationRunner>().RunScheduledAsync(default);

        (await RowsAsync(host.ConnectionString)).Should().Be(0L);
    }

    [Fact]
    public async Task Seed_ShouldRunAsBefore_WhenThereIsNoStore()
    {
        await using var host = await MarketingHost.CreateAsync(new Dictionary<string, string?>(), root: root);

        await ActivatorUtilities.CreateInstance<SeedImportBackgroundService>(host.Factory.Services).StartAsync(default);

        (await RowsAsync(host.ConnectionString) > 0).Should().BeTrue();
    }

    [Fact]
    public void Gate_ShouldOpenAfterItsCheckInterval_WhenTheStoreIsRetired()
    {
        var store = Path.Combine(root, "marketing.db");
        File.WriteAllBytes(store, []);
        var time = new FakeTimeProvider(DateTimeOffset.UtcNow);
        var gate = new SqliteImportGate(new SqliteImportSource(store), time);

        gate.IsPending.Should().BeTrue();
        File.Move(store, Path.Combine(root, "marketing.imported-20261109120000.db"));
        gate.IsPending.Should().BeTrue();
        time.Advance(SqliteImportGate.CheckEvery);
        gate.IsPending.Should().BeFalse();
    }

    /// <summary>Counts the rows of every table the import copies into.</summary>
    private static async Task<long> RowsAsync(string connectionString)
    {
        var counts = SqliteImportTables.All.Select(table => $"(SELECT COUNT(*) FROM marketing.{table.Target})");
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand($"SELECT {string.Join(" + ", counts)}", connection);
        return (long)(await command.ExecuteScalarAsync())!;
    }

    private static async Task<string?> CodeAsync(HttpResponseMessage response)
    {
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return document.RootElement.TryGetProperty("code", out var code) ? code.GetString() : null;
    }
}
