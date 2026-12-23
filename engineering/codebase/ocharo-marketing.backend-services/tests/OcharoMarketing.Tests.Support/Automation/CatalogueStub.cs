using System.Collections.Concurrent;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace OcharoMarketing.Tests.Support.Automation;

/// <summary>Answers as Ocharo Catalogue's public API does, in the wire shape its feed is frozen at.</summary>
internal sealed class CatalogueStub : HttpMessageHandler
{
    /// <summary>The catalogue's address, as <c>Marketing:CatalogueBaseUrl</c> names it.</summary>
    public const string Origin = "https://catalogue.test";

    private const string FeedPath = "/api/public/catalogue";
    private const string MediaPath = "/api/catalogue/media/";

    /// <summary>The smallest bytes Marketing takes for a PNG.</summary>
    private static readonly byte[] PngSignature = [137, 80, 78, 71, 13, 10, 26, 10];

    private static readonly JsonSerializerOptions Wire = new(JsonSerializerDefaults.Web);

    private readonly ConcurrentQueue<string> _requests = new();
    private readonly ConcurrentDictionary<string, byte[]> _images = new();

    /// <summary>Gets the entries every language's feed lists.</summary>
    public List<JsonNode> Products { get; } = [];

    /// <summary>Gets the entries only one language's feed lists.</summary>
    public Dictionary<string, List<JsonNode>> ProductsIn { get; } = [];

    /// <summary>Gets or sets the release each feed names; null leaves it out, as an earlier catalogue does.</summary>
    public JsonNode? Release { get; set; }

    /// <summary>Gets or sets what answers instead of the feed; null answers the feed.</summary>
    public Func<string, Task<HttpResponseMessage?>>? Override { get; set; }

    /// <summary>Gets the image addresses asked for, in order.</summary>
    public IReadOnlyList<string> Downloads => _requests.Where(x => x.StartsWith(MediaPath)).ToArray();

    /// <summary>Gets how often a feed was asked for.</summary>
    public int FeedReads => _requests.Count(x => x.StartsWith(FeedPath));

    /// <summary>Lists a well-formed product with a main image of its own, and returns its entry.</summary>
    public JsonNode Add(string id, int revision = 1)
    {
        var entry = Entry(id, revision);
        Products.Add(entry);
        return entry;
    }

    /// <summary>Builds a well-formed entry whose images this stub serves.</summary>
    public JsonNode Entry(string id, int revision = 1)
    {
        return JsonSerializer.SerializeToNode(new
        {
            id,
            garmentType = "nimcha",
            garmentName = "Nimcha",
            variantCode = "v01",
            name = $"Nimcha {id}",
            fabric = "Atlas",
            decoration = (string?)null,
            description = (string?)null,
            localeStatus = "approved",
            locales = new
            {
                uz = Copy("Nimcha"),
                ru = Copy("Жилет"),
                en = Copy("Waistcoat"),
                additional = new { },
            },
            sizes = new[] { "S", "M" },
            pricing = new { currency = "UZS", status = "confirmed", retail = 180000, wholesale = (long?)null },
            images = new[] { Image("cutout", $"{id}:r{revision}") },
            tags = Array.Empty<string>(),
            revision,
            updatedAt = DateTimeOffset.UnixEpoch,
            availability = "in-stock",
            availableSizes = new[] { "S" },
        }, Wire)!;
    }

    /// <summary>Builds an image entry whose bytes this stub serves.</summary>
    public object Image(string role, string content, int size = 0)
    {
        byte[] bytes = [.. PngSignature, .. Encoding.UTF8.GetBytes(content), .. new byte[size]];
        var sha = Convert.ToHexStringLower(SHA256.HashData(bytes));
        _images[sha] = bytes;
        return new { role, url = MediaPath + sha, previewUrl = (string?)null, sha256 = sha };
    }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var address = request.RequestUri!;
        _requests.Enqueue(address.PathAndQuery);
        if (Override is not null && await Override(address.PathAndQuery).WaitAsync(ct) is { } reply) return reply;
        if (address.AbsolutePath == FeedPath) return Feed(address.Query.Split('=')[^1]);
        return _images.TryGetValue(address.AbsolutePath[MediaPath.Length..], out var bytes)
            ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(bytes) }
            : new HttpResponseMessage(HttpStatusCode.NotFound);
    }

    private HttpResponseMessage Feed(string locale)
    {
        var products = Products.Concat(ProductsIn.GetValueOrDefault(locale) ?? []);
        var feed = JsonSerializer.SerializeToNode(new
        {
            brand = "OCHARO",
            currency = "UZS",
            locale,
            generatedAt = DateTimeOffset.UnixEpoch,
            priceNote = (string?)null,
            garmentTypes = Array.Empty<object>(),
            collections = Array.Empty<object>(),
            products = products.Select(x => x.DeepClone()).ToArray(),
        }, Wire)!;
        if (Release is not null) feed["release"] = Release.DeepClone();
        return new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(feed.ToJsonString(Wire), Encoding.UTF8, "application/json"),
        };
    }

    private static object Copy(string name) =>
        new { status = "approved", name, fabric = "Atlas", decoration = (string?)null, description = (string?)null };
}
