using System.Net;
using System.Text.Json;
using AwesomeAssertions;
using OcharoMarketing.Tests.E2E.Posts;
using OcharoMarketing.Tests.Support;
using OcharoMarketing.Tests.Support.Assets;
using SkiaSharp;
using Xunit;
using static OcharoMarketing.Tests.Support.MarketingTestIdentity;

namespace OcharoMarketing.Tests.E2E.Assets;

/// <summary>Previews, the configured upload size, and archive and delete of an asset over HTTP.</summary>
public sealed class AssetRoutesTests
{
    private const string Assets = "/api/marketing/assets";
    private const int Megabyte = 1_048_576;

    [Fact]
    public async Task Preview_ShouldServeASmallWebp_ToWhoeverMayOpenTheAsset()
    {
        await using var host = await PostHost.CreateAsync();
        using var viewer = await host.SignedInAsync(Viewer);
        using var outsider = await host.SignedInAsync(Outsider);
        using var anonymous = host.Host.Client();

        using var first = await viewer.GetAsync($"{Assets}/front/preview");
        using var second = await viewer.GetAsync($"{Assets}/front/preview");

        first.StatusCode.Should().Be(HttpStatusCode.OK);
        first.Content.Headers.ContentType!.MediaType.Should().Be("image/webp");
        var bytes = await first.Content.ReadAsByteArrayAsync();
        using var codec = SKCodec.Create(SKData.CreateCopy(bytes));
        (codec.Info.Width, codec.Info.Height).Should().Be((120, 200));
        (await second.Content.ReadAsByteArrayAsync()).Should().Equal(bytes);
        (await outsider.GetAsync($"{Assets}/front/preview")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await anonymous.GetAsync($"{Assets}/front/preview")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await viewer.GetAsync($"{Assets}/unknown/preview")).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Preview_ShouldAnswer422_WhenTheStoredBytesAreNoPicture()
    {
        await using var host = await PostHost.CreateAsync();
        using var client = await host.SignedInAsync(Owner);
        var asset = await PostHost.ReadAsync(await UploadAsync(client, 64));

        using var preview = await client.GetAsync($"{Assets}/{asset.GetProperty("id").GetString()}/preview");

        preview.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
    }

    [Fact]
    public async Task Upload_ShouldFollowTheConfiguredSize_WhenItIsRaisedOrLowered()
    {
        await using var raised = await PostHost.CreateAsync(("Marketing:MaximumAssetBytes", $"{30 * Megabyte}"));
        await using var lowered = await PostHost.CreateAsync(("Marketing:MaximumAssetBytes", $"{Megabyte}"));
        using var wide = await raised.SignedInAsync(Owner);
        using var narrow = await lowered.SignedInAsync(Owner);

        var stored = await PostHost.ReadAsync(await UploadAsync(wide, 28 * Megabyte));
        var refused = await PostHost.ReadAsync(
            await UploadAsync(narrow, Megabyte + 1), HttpStatusCode.RequestEntityTooLarge);

        stored.GetProperty("byteLength").GetInt64().Should().Be(28 * Megabyte);
        refused.GetProperty("detail").GetString().Should().Be("Choose a nonempty image smaller than 1 MB.");
    }

    [Fact]
    public async Task Upload_ShouldRefuseAPicture_WhenItsHeaderNamesTooManyPixels()
    {
        await using var host = await PostHost.CreateAsync();
        using var client = await host.SignedInAsync(Owner);

        var refused = await PostHost.ReadAsync(
            await UploadAsync(client, ClaimedPicture.Of(SKEncodedImageFormat.Jpeg, 48_000, 48_000)),
            HttpStatusCode.RequestEntityTooLarge);

        refused.GetProperty("detail").GetString().Should().Be("Choose an image of at most 40 megapixels.");
    }

    [Fact]
    public async Task Asset_ShouldBeListedArchivedAndDeleted_AndRefusedWhileInUse()
    {
        await using var host = await PostHost.CreateAsync();
        using var client = await host.SignedInAsync(Owner);
        var spare = (await PostHost.ReadAsync(await UploadAsync(client, 64))).GetProperty("id").GetString();

        var inUse = await PostHost.ReadAsync(
            await client.DeleteAsync($"{Assets}/front"), HttpStatusCode.Conflict);
        await PostHost.ReadAsync(await client.PostAsync($"{Assets}/{spare}/archive", null));
        var archived = await PostHost.ReadAsync(await client.GetAsync($"{Assets}?isArchived=true"));
        await PostHost.ReadAsync(await client.PostAsync($"{Assets}/{spare}/restore", null));
        using var deleted = await client.DeleteAsync($"{Assets}/{spare}");
        var left = await PostHost.ReadAsync(await client.GetAsync($"{Assets}?role=front"));

        inUse.GetProperty("detail").GetString().Should().Be(
            "This image is in use: product “Nimcha vest”. Take it out of there first.");
        Ids(archived).Should().Equal(spare);
        deleted.StatusCode.Should().Be(HttpStatusCode.NoContent);
        Ids(left).Should().Equal("front");
    }

    private static IEnumerable<string?> Ids(JsonElement page) =>
        page.GetProperty("items").EnumerateArray().Select(x => x.GetProperty("id").GetString());

    /// <summary>Uploads that many bytes that start as a PNG does.</summary>
    private static async Task<HttpResponseMessage> UploadAsync(HttpClient client, int length)
    {
        var bytes = new byte[length];
        CardFixtures.Image(true).Bytes.AsSpan(0, 8).CopyTo(bytes);
        return await UploadAsync(client, bytes);
    }

    private static async Task<HttpResponseMessage> UploadAsync(HttpClient client, byte[] bytes)
    {
        using var form = new MultipartFormDataContent
        {
            { new ByteArrayContent(bytes), "file", "spare.png" },
            { new StringContent("Test"), "provenance" },
            { new StringContent(Guid.NewGuid().ToString()), "operationId" },
        };
        return await client.PostAsync(Assets, form);
    }
}
