using System.Net;
using System.Text.Json.Nodes;
using AwesomeAssertions;
using OcharoMarketing.Application.Automation.Models;
using OcharoMarketing.Tests.Support.Automation;
using Xunit;

namespace OcharoMarketing.Tests.Integration.Automation;

/// <summary>A withdrawn release takes its products out of use; an empty feed without that word is an outage.</summary>
public sealed class WithdrawnReleaseTests : IAsyncLifetime
{
    private const string Withdrawn = """{"id":"r-1","publishedAtUtc":"2026-12-01T08:00:00Z","isWithdrawn":true}""";
    private const string Published = """{"id":"r-2","publishedAtUtc":"2026-12-02T08:00:00Z","isWithdrawn":false}""";

    private AutomationHarness harness = null!;

    private CatalogueStub Catalogue => harness.Catalogue;

    public async Task InitializeAsync()
    {
        harness = await AutomationHarness.CreateAsync();
        Catalogue.Release = JsonNode.Parse(Published);
        Catalogue.Add("first-v01");
        Catalogue.Add("second-v01");
        await SyncAsync();
    }

    public async Task DisposeAsync() => await harness.DisposeAsync();

    [Fact]
    public async Task Sync_ShouldWithdrawEveryProduct_WhenTheReleaseIsWithdrawn()
    {
        Withdraw();

        var report = await SyncAsync();

        report.WithdrawnProductIds.Should().BeEquivalentTo("first-v01", "second-v01");
        report.Warnings.Should().BeEmpty();
        report.Received.Should().Be(0);
        (await IsWithdrawnAsync("first-v01")).Should().BeTrue();
        (await IsWithdrawnAsync("second-v01")).Should().BeTrue();
        (await IsWithdrawnAsync(AutomationHarness.Seed)).Should().BeFalse("the catalogue never listed it");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("null")]
    [InlineData("\"r-1\"")]
    [InlineData("""{"id":"r-1"}""")]
    [InlineData("""{"id":"r-1","isWithdrawn":"true"}""")]
    [InlineData(Published)]
    public async Task Sync_ShouldWithdrawNothingAndSaySo_WhenAnEmptyFeedNamesNoWithdrawal(string? release)
    {
        Catalogue.Products.Clear();
        Catalogue.Release = null;
        if (release is not null) Answer($$"""{"release":{{release}},"products":[]}""");

        var report = await SyncAsync();

        report.WithdrawnProductIds.Should().BeEmpty();
        report.Warnings.Should().ContainSingle().Which.Should().StartWith("Nothing was withdrawn.");
        (await IsWithdrawnAsync("first-v01")).Should().BeFalse();
    }

    [Fact]
    public async Task Sync_ShouldWithdrawNothing_WhenOneLanguageStillAnswersEmptyWithoutTheWithdrawal()
    {
        Withdraw();
        Catalogue.Override = path => Task.FromResult(path.EndsWith("ru") ? Json("""{"products":[]}""") : null);

        (await SyncAsync()).WithdrawnProductIds.Should().BeEmpty();
    }

    [Fact]
    public async Task Sync_ShouldBringTheProductsBack_WhenANewReleaseFollowsAWithdrawal()
    {
        var products = Catalogue.Products.ToArray();
        Withdraw();
        await SyncAsync();
        Catalogue.Products.AddRange(products);
        Catalogue.Release = JsonNode.Parse(Published);

        var report = await SyncAsync();

        report.WithdrawnProductIds.Should().BeEmpty();
        report.Updated.Should().Be(2);
        (await IsWithdrawnAsync("first-v01")).Should().BeFalse();
        (await IsWithdrawnAsync("second-v01")).Should().BeFalse();
    }

    private void Withdraw()
    {
        Catalogue.Products.Clear();
        Catalogue.Release = JsonNode.Parse(Withdrawn);
    }

    private void Answer(string body) => Catalogue.Override = _ => Task.FromResult<HttpResponseMessage?>(Json(body));

    private static HttpResponseMessage Json(string body) =>
        new(HttpStatusCode.OK) { Content = new StringContent(body) };

    private async Task<CatalogueSyncReport> SyncAsync()
    {
        await using var pass = harness.NewPass();
        return await pass.Sync.SyncAsync(default);
    }

    private async Task<bool> IsWithdrawnAsync(string id)
    {
        await using var pass = harness.NewPass();
        return (await pass.Stores.Products.FindProductAsync(id, default))!.WithdrawnAt is not null;
    }
}
