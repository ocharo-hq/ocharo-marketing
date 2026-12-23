using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using AwesomeAssertions;
using OcharoMarketing.Infrastructure.Core;
using OcharoMarketing.Tests.Support;
using OcharoMarketing.Tests.Support.Automation;
using WoD.Sdk.Beta.Be.Foundation.Errors;
using Xunit;

namespace OcharoMarketing.Tests.Integration.Automation;

/// <summary>A sync over bad products, withdrawn products, known images and a catalogue that fails.</summary>
public sealed class CatalogueSyncTests : IAsyncLifetime
{
    private AutomationHarness _harness = null!;

    private CatalogueStub Catalogue => _harness.Catalogue;

    public async Task InitializeAsync() => _harness = await AutomationHarness.CreateAsync();
    public async Task DisposeAsync() => await _harness.DisposeAsync();

    [Theory]
    [InlineData("images")]
    [InlineData("sizes")]
    [InlineData("locales")]
    [InlineData("revision")]
    public async Task Sync_ShouldSkipAndNameOneMalformedProduct_AndSaveTheRest(string missing)
    {
        Catalogue.Add("first-v01");
        Catalogue.Add("bad-v01").AsObject().Remove(missing);
        Catalogue.Add("last-v01");
        await using var pass = _harness.NewPass();

        var report = await pass.Sync.SyncAsync(default);

        report.Received.Should().Be(3);
        report.NewProductIds.Should().Equal("first-v01", "last-v01");
        report.Warnings.Should().ContainSingle().Which.Should().StartWith("bad-v01: skipped");
    }

    [Theory]
    [InlineData("""{"id":7,"name":"A number for an id"}""")]
    [InlineData("""{"name":"No id"}""")]
    [InlineData("""{"id":"nul\u0000v01"}""")]
    [InlineData("null")]
    [InlineData("\"text\"")]
    public async Task Sync_ShouldNameAnEntryByItsPlace_WhenItHasNoUsableId(string entry)
    {
        Catalogue.Add("first-v01");
        Catalogue.Products.Add(JsonNode.Parse(entry)!);
        if (Catalogue.Products[^1] is null) Catalogue.Products[^1] = JsonValue.Create(0);
        Catalogue.Add("last-v01");
        await using var pass = _harness.NewPass();

        var report = await pass.Runner.SyncCatalogueAsync(default);

        report.NewProductIds.Should().Equal("first-v01", "last-v01");
        report.Warnings.Should().Contain(x => x.StartsWith("#2: skipped"));
    }

    [Fact]
    public async Task Sync_ShouldSkipAProduct_WhenTheDatabaseRefusesItsText()
    {
        Catalogue.Add("bad-v01")["name"] = "Nim\u0000cha";
        Catalogue.Add("good-v01");
        await using var pass = _harness.NewPass();

        var report = await pass.Runner.SyncCatalogueAsync(default);

        report.NewProductIds.Should().Equal("good-v01");
        report.Warnings.Should().ContainSingle().Which.Should().Be("bad-v01: skipped, it could not be saved.");
    }

    [Fact]
    public async Task Sync_ShouldSkipAProductWithoutAMainImage_AndKeepOneWithoutItsModelPhoto()
    {
        Catalogue.Add("bare-v01")["images"] = new JsonArray();
        var product = Catalogue.Add("nimcha-v01");
        product["images"]!.AsArray().Add(JsonSerializer.SerializeToNode(
            new { role = "model", url = "/api/catalogue/media/gone", sha256 = new string('0', 64) }));
        await using var pass = _harness.NewPass();

        var report = await pass.Sync.SyncAsync(default);

        report.NewProductIds.Should().Equal("nimcha-v01");
        report.Warnings.Should().HaveCount(2);
        report.Warnings.Should().Contain(x => x.StartsWith("bare-v01: skipped"));
        report.Warnings.Should().Contain(x => x.StartsWith("nimcha-v01: saved without its model photo"));
        (await pass.Stores.Products.FindProductAsync("nimcha-v01", default))!.AssetIds
            .Should().Equal("nimcha-v01-front");
    }

    [Fact]
    public async Task Sync_ShouldWithdrawAProductNoLanguageLists_AndBringItBackWhenItReturns()
    {
        Catalogue.Add("stays-v01");
        Catalogue.Add("leaves-v01");
        await SyncAsync();
        var entry = Catalogue.Products[1];
        Catalogue.Products.RemoveAt(1);

        var left = await SyncAsync();
        var withdrawn = await FindAsync("leaves-v01");
        Catalogue.Products.Add(entry);
        var returned = await SyncAsync();

        left.WithdrawnProductIds.Should().Equal("leaves-v01");
        withdrawn.WithdrawnAt.Should().NotBeNull();
        (await FindAsync("stays-v01")).WithdrawnAt.Should().BeNull();
        (await FindAsync(AutomationHarness.Seed)).WithdrawnAt.Should().BeNull();
        (returned.Created, returned.Updated).Should().Be((0, 2));
        (await FindAsync("leaves-v01")).WithdrawnAt.Should().BeNull();
    }

    [Fact]
    public async Task Sync_ShouldKeepAProduct_WhenAnotherLanguageStillListsIt()
    {
        Catalogue.Add("stays-v01");
        Catalogue.Add("russian-v01");
        await SyncAsync();
        Catalogue.ProductsIn["ru"] = [Catalogue.Products[1]];
        Catalogue.Products.RemoveAt(1);

        var report = await SyncAsync();

        report.WithdrawnProductIds.Should().BeEmpty();
        (await FindAsync("russian-v01")).WithdrawnAt.Should().BeNull();
    }

    [Theory]
    [InlineData("another language fails")]
    [InlineData("an entry has no id")]
    [InlineData("nothing is listed")]
    public async Task Sync_ShouldWithdrawNothingAndSaySo_WhenTheReadIsNotWhole(string gap)
    {
        Catalogue.Add("first-v01");
        Catalogue.Add("second-v01");
        await SyncAsync();
        Catalogue.Products.RemoveAt(1);
        if (gap.StartsWith("another"))
            Catalogue.Override = path => Task.FromResult(
                path.EndsWith("en") ? new HttpResponseMessage(HttpStatusCode.ServiceUnavailable) : null);
        else if (gap.StartsWith("an entry"))
            Catalogue.Products.Add(JsonNode.Parse("""{"name":"No id"}""")!);
        else
            Catalogue.Products.Clear();

        var report = await SyncAsync();

        report.WithdrawnProductIds.Should().BeEmpty();
        report.Warnings.Should().Contain(x => x.StartsWith("Nothing was withdrawn."));
        (await FindAsync("second-v01")).WithdrawnAt.Should().BeNull();
    }

    [Fact]
    public async Task Sync_ShouldDownloadAnImageOnce_AndAgainOnlyWhenItsHashChanges()
    {
        Catalogue.Add("nimcha-v01");

        var first = await SyncAsync();
        var second = await SyncAsync();
        Catalogue.Products[0] = Catalogue.Entry("nimcha-v01", revision: 2);
        var third = await SyncAsync();
        var fourth = await SyncAsync();

        (first.ImagesStored, second.ImagesStored, third.ImagesStored, fourth.ImagesStored).Should().Be((1, 0, 1, 0));
        Catalogue.Downloads.Should().HaveCount(2).And.OnlyHaveUniqueItems();
        (await FindAsync("nimcha-v01")).HeroAssetId.Should().StartWith("nimcha-v01-front-");
    }

    [Fact]
    public async Task Sync_ShouldSkipAProduct_WhenItsImageIsOverTheLimit()
    {
        Catalogue.Add("huge-v01")["images"] = new JsonArray(
            JsonSerializer.SerializeToNode(Catalogue.Image("cutout", "huge", size: 5000)));
        Catalogue.Add("small-v01");
        await using var pass = _harness.NewPass(
            new MarketingOptions { CatalogueBaseUrl = CatalogueStub.Origin, MaximumAssetBytes = 4000 });

        var report = await pass.Sync.SyncAsync(default);

        report.NewProductIds.Should().Equal("small-v01");
        report.Warnings.Should().ContainSingle().Which
            .Should().StartWith("huge-v01: skipped.").And.Contain("too large");
    }

    [Theory]
    [InlineData("https://elsewhere.test/api/catalogue/media/")]
    [InlineData("//elsewhere.test/")]
    public async Task Sync_ShouldNeverFetchAnImageFromAnotherAddress(string address)
    {
        var image = Catalogue.Add("nimcha-v01")["images"]![0]!;
        image["url"] = address + image["sha256"];

        var report = await SyncAsync();

        report.Created.Should().Be(0);
        Catalogue.Downloads.Should().BeEmpty();
    }

    [Theory]
    [InlineData(null, 409)]
    [InlineData(CatalogueStub.Origin, 502)]
    public async Task Sync_ShouldAnswerInEnglishWhy_WhenTheCatalogueCannotBeRead(string? address, int status)
    {
        Catalogue.Override = _ => Task.FromResult<HttpResponseMessage?>(new(HttpStatusCode.ServiceUnavailable));
        await using var pass = _harness.NewPass(new MarketingOptions { CatalogueBaseUrl = address });

        var refused = await FluentActions.Awaiting(() => pass.Sync.SyncAsync(default))
            .Should().ThrowExactlyAsync<AppException>();

        ErrorStatus.Of(refused.Which).Should().Be(status);
        refused.Which.Message.Should().Contain(address is null ? "Marketing:CatalogueBaseUrl" : "HTTP 503");
    }

    private async Task<Application.Automation.Models.CatalogueSyncReport> SyncAsync()
    {
        await using var pass = _harness.NewPass();
        return await pass.Sync.SyncAsync(default);
    }

    private async Task<Application.Products.Models.ProductModel> FindAsync(string id)
    {
        await using var pass = _harness.NewPass();
        return (await pass.Stores.Products.FindProductAsync(id, default))!;
    }
}
