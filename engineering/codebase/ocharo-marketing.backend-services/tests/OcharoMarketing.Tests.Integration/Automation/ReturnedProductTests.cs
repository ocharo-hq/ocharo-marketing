using System.Net;
using System.Text.Json.Nodes;
using AwesomeAssertions;
using OcharoMarketing.Tests.Support.Automation;
using Xunit;

namespace OcharoMarketing.Tests.Integration.Automation;

/// <summary>A withdrawn product is usable again as soon as the catalogue lists it in any language.</summary>
public sealed class ReturnedProductTests : IAsyncLifetime
{
    private AutomationHarness _harness = null!;

    private CatalogueStub Catalogue => _harness.Catalogue;

    public async Task InitializeAsync() => _harness = await AutomationHarness.CreateAsync();
    public async Task DisposeAsync() => await _harness.DisposeAsync();

    [Theory]
    [InlineData("ru")]
    [InlineData("en")]
    public async Task Sync_ShouldBringAProductBack_WhenOnlyAnotherLanguageListsItAgain(string locale)
    {
        var entry = await WithdrawAsync("leaves-v01");
        Catalogue.ProductsIn[locale] = [entry];

        await SyncAsync();

        (await IsWithdrawnAsync("leaves-v01")).Should().BeFalse();
        (await IsWithdrawnAsync("gone-v01")).Should().BeTrue("no language lists it");
    }

    [Fact]
    public async Task Sync_ShouldBringAListedProductBack_WhenAnotherLanguageCannotBeRead()
    {
        var entry = await WithdrawAsync("leaves-v01");
        Catalogue.ProductsIn["ru"] = [entry];
        Catalogue.Override = path => Task.FromResult(
            path.EndsWith("en") ? new HttpResponseMessage(HttpStatusCode.ServiceUnavailable) : null);

        await SyncAsync();

        (await IsWithdrawnAsync("leaves-v01")).Should().BeFalse("a listed product is listed, whatever else failed");
        (await IsWithdrawnAsync("gone-v01")).Should().BeTrue();
    }

    /// <summary>Lists three products, then withdraws the named one and <c>gone-v01</c>.</summary>
    private async Task<JsonNode> WithdrawAsync(string id)
    {
        Catalogue.Add("stays-v01");
        var entry = Catalogue.Add(id);
        Catalogue.Add("gone-v01");
        await SyncAsync();
        Catalogue.Products.RemoveAt(2);
        Catalogue.Products.RemoveAt(1);
        await SyncAsync();
        (await IsWithdrawnAsync(id)).Should().BeTrue();
        return entry;
    }

    private async Task SyncAsync()
    {
        await using var pass = _harness.NewPass();
        await pass.Sync.SyncAsync(default);
    }

    private async Task<bool> IsWithdrawnAsync(string id)
    {
        await using var pass = _harness.NewPass();
        return (await pass.Stores.Products.FindProductAsync(id, default))!.WithdrawnAt is not null;
    }
}
