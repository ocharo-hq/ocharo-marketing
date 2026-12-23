using System.IO.Compression;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Xml.Linq;
using Npgsql;
using OcharoBlog.Domain.Blog;

namespace OcharoBlog.Tests.E2E;

/// <summary>Characters XML cannot hold, such as the U+000B a paste from Word carries.</summary>
public sealed class ForbiddenTextTests
{
    private const string Stories = "/api/blog/articles";
    private const string Settings = "/api/blog/settings";

    /// <summary>What an earlier release let a save store; PostgreSQL itself refuses NUL and lone surrogates.</summary>
    private const string Stored = "\u000b\u0001\ufffe";

    [Theory]
    [InlineData("\\u000b", "U+000B")]
    [InlineData("\\u0001", "U+0001")]
    [InlineData("\\ufffe", "U+FFFE")]
    [InlineData("\\u0000", "U+0000")]
    [InlineData("\\ud800", "U+D800")]
    public async Task Save_ShouldAnswer400NamingTheField_WhenTheTitleHoldsOne(string escape, string named)
    {
        await using var harness = new BlogHarness();
        using var client = harness.Client();
        var body = "{\"slug\":\"a-story\",\"topic\":\"style\",\"title\":\"A sto" + escape + "ry\"}";

        using var content = new StringContent(body, Encoding.UTF8, "application/json");
        using var response = await client.PostAsync(Stories, content);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>();

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        problem.GetProperty("code").GetString().Should().Be("Validation");
        problem.GetProperty("detail").GetString().Should().Contain("title").And.Contain(named);
    }

    [Fact]
    public async Task Save_ShouldKeepLettersOutsideTheFirstPlane_WhenTheTextHoldsWholePairs()
    {
        await using var harness = new BlogHarness();
        using var client = harness.Client();
        const string Title = "Ipak 🧵 va adras\u0085 \ufffd";

        await PublicContent.PublishAsync(client, PublicContent.Story("a-story") with { Title = Title });

        TitlesOf(await client.GetStringAsync("/feed.xml")).Should().Contain(Title);
    }

    [Theory]
    [InlineData("create")]
    [InlineData("update")]
    public async Task StorySave_ShouldRefuseEachText_WhenItHoldsOne(string save)
    {
        await using var harness = new BlogHarness();
        using var client = harness.Client();
        var story = PublicContent.Textile("a-full-story", new string('a', 64)) with
        {
            ExpectedRevision = 1,
            Excerpt = "An excerpt.",
            Format = "Wardrobe puzzle",
            ReaderPromise = "A promise.",
            Takeaway = "A takeaway.",
            ClosingQuestion = "A question?",
            CardPrompt = "A prompt",
            SeoTitle = "A search title",
            SeoDescription = "A search description.",
            TranslationKey = "a-group",
            ChangeSummary = "What changed",
            TextileSlugs = ["a-panel"],
            RelatedSlugs = ["another-story"],
            ProductIds = ["nimcha"],
            Sections = [new ArticleSection("A heading", ["One.", "Two."], ["An item"], [0], "plain")],
            Textile = new TextileDetails(
                "T-1", "Collection", "Bukhara", "19th century", "Silk", "Ikat", "2 m", "Unknown", "A note"),
            Cover = new ArticleCover(new string('a', 64), "A silk panel", "The whole panel", "wide"),
        };
        var body = JsonSerializer.SerializeToNode(story, JsonSerializerOptions.Web)!;
        var stories = await client.GetFromJsonAsync<JsonElement>(Stories);
        var route = save == "create" ? Stories : $"{Stories}/{stories[0].GetProperty("id").GetString()}";
        var method = save == "create" ? HttpMethod.Post : HttpMethod.Put;

        (await AcceptedAsync(client, method, route, body)).Should().BeEmpty();
    }

    [Fact]
    public async Task TopicSave_ShouldRefuseEachText_WhenItHoldsOne()
    {
        await using var harness = new BlogHarness();
        using var client = harness.Client();
        var labels = new { name = "Matolar", @short = "Mato", description = "Matolar haqida." };
        var body = JsonSerializer.SerializeToNode(new
        {
            expectedRevision = 0,
            name = "Textiles",
            @short = "Cloth",
            description = "About cloth.",
            sortOrder = 9,
            translations = new { uz = labels, ru = labels },
        })!;

        (await AcceptedAsync(client, HttpMethod.Put, "/api/blog/topics/cloth", body)).Should().BeEmpty();
    }

    [Fact]
    public async Task SettingsSave_ShouldRefuseEachText_WhenItHoldsOne()
    {
        await using var harness = new BlogHarness();
        using var client = harness.Client();
        var body = (await client.GetFromJsonAsync<JsonNode>(Settings))!;
        var revision = body["revision"]!.GetValue<int>();
        body.AsObject().Remove("revision");
        body["expectedRevision"] = revision;
        body["settings"]!["baseUrl"] = PublicContent.Address;

        (await AcceptedAsync(client, HttpMethod.Put, Settings, body)).Should().BeEmpty();
    }

    [Fact]
    public async Task FeedsAndExports_ShouldLeaveThemOut_WhenAnEarlierReleaseStoredThem()
    {
        await using var harness = new BlogHarness();
        using var client = harness.Client();
        var cover = await PublicContent.UploadAsync(client, PublicContent.Photograph(1600, 900));
        await PublicContent.SetAddressAsync(client);
        await PublicContent.PublishAsync(client, PublicContent.Story("a-story"));
        await PublicContent.PublishAsync(client, PublicContent.Textile("a-panel", cover));
        await PublicContent.PublishAsync(client, PublicContent.Guide("a-guide"));
        await StoreAsync(harness.Database, "articles", "title", "excerpt", "intro", "format");
        await StoreAsync(harness.Database, "topics", "name", "short", "description");
        await StoreAsync(harness.Database, "site_settings", "title", "homeDescription");

        foreach (var feed in new[] { "/feed.xml", "/atlas/feed.xml", "/wear/feed.xml" })
        {
            using var response = await client.GetAsync(feed);
            response.StatusCode.Should().Be(HttpStatusCode.OK, feed);
            TitlesOf(await response.Content.ReadAsStringAsync()).Should().Contain("A considered occasion", feed);
        }

        XDocument.Parse(await client.GetStringAsync("/sitemap.xml")).Root!.Elements().Should().NotBeEmpty();
        foreach (var app in new[] { "site", "atlas", "wear", "catalogue" })
        {
            using var response = await client.GetAsync($"/api/blog/export/{app}.zip");
            response.StatusCode.Should().Be(HttpStatusCode.OK, app);
            using var zip = new ZipArchive(await response.Content.ReadAsStreamAsync());
            foreach (var entry in zip.Entries.Where(entry => Path.GetExtension(entry.Name) is ".xml" or ".html"))
            {
                using var reader = new StreamReader(entry.Open());
                var text = await reader.ReadToEndAsync();
                text.Should().NotContainAny(["\u000b", "\u0001", "\ufffe"], $"{app}/{entry.FullName}");
                if (entry.Name.EndsWith(".xml", StringComparison.Ordinal)) _ = XDocument.Parse(text);
            }
        }
    }

    [Fact]
    public async Task Story_ShouldSaveAsItWasOpened_WhenAnEarlierReleaseStoredThem()
    {
        await using var harness = new BlogHarness();
        using var client = harness.Client();
        var story = PublicContent.Story("a-story");
        await PublicContent.PublishAsync(client, story);
        await StoreAsync(harness.Database, "articles", "title");
        var listed = await client.GetFromJsonAsync<JsonElement>($"{Stories}?q=a-story");
        var id = listed[0].GetProperty("id").GetString();

        var opened = (await client.GetFromJsonAsync<JsonElement>($"{Stories}/{id}")).GetProperty("document");
        using var saved = await client.PutAsJsonAsync(
            $"{Stories}/{id}",
            story with { Title = opened.GetProperty("title").GetString()!, ExpectedRevision = 2 });

        opened.GetProperty("title").GetString().Should().Be(story.Title);
        saved.StatusCode.Should().Be(HttpStatusCode.OK, await saved.Content.ReadAsStringAsync());
    }

    /// <summary>Sends the body once per text in it, that text spoilt; returns the texts not refused for it.</summary>
    private static async Task<List<string>> AcceptedAsync(
        HttpClient client,
        HttpMethod method,
        string route,
        JsonNode body)
    {
        var texts = Texts(body).ToList();
        texts.Should().NotBeEmpty();
        var accepted = new List<string>();
        foreach (var path in texts)
        {
            var spoilt = body.DeepClone();
            var text = At(spoilt, path);
            text.ReplaceWith(text.GetValue<string>() + "\u000b");
            using var request = new HttpRequestMessage(method, route) { Content = JsonContent.Create(spoilt) };
            using var response = await client.SendAsync(request);
            var answer = await response.Content.ReadAsStringAsync();
            var detail = JsonDocument.Parse(answer).RootElement.TryGetProperty("detail", out var said)
                ? said.GetString()
                : null;
            if (response.StatusCode != HttpStatusCode.BadRequest || detail?.Contains("U+000B") != true)
                accepted.Add($"{path}: {(int)response.StatusCode} {detail}");
        }

        return accepted;
    }

    /// <summary>Lists the path of every text in a body; an empty field fails the test, which cannot try it.</summary>
    private static IEnumerable<string> Texts(JsonNode? node, string path = "$")
    {
        node.Should().NotBeNull($"{path} must hold a value to try");
        return node switch
        {
            JsonObject fields => fields.SelectMany(field => Texts(field.Value, $"{path}.{field.Key}")),
            JsonArray items => items.SelectMany((item, index) => Texts(item, $"{path}[{index}]")),
            _ => node!.GetValueKind() == JsonValueKind.String ? [path] : [],
        };
    }

    private static JsonNode At(JsonNode root, string path)
    {
        return path[1..].Split(['.', '['], StringSplitOptions.RemoveEmptyEntries).Aggregate(root, (node, step) =>
            step.EndsWith(']') ? node[int.Parse(step[..^1])]! : node[step]!);
    }

    private static List<string> TitlesOf(string feed)
    {
        return XDocument.Parse(feed).Descendants("item").Select(item => item.Element("title")!.Value).ToList();
    }

    /// <summary>Puts <see cref="Stored"/> inside a table's texts, as a save of an earlier release could.</summary>
    private static async Task StoreAsync(string database, string table, params string[] fields)
    {
        await using var connection = new NpgsqlConnection(database);
        await connection.OpenAsync();
        foreach (var field in fields)
        {
            await using var command = new NpgsqlCommand(
                $"UPDATE blog.{table} SET json = jsonb_set(json, ARRAY[$1], to_jsonb(overlay("
                    + "json ->> $1 PLACING $2 FROM 2 FOR 0))) WHERE json ->> $1 <> ''",
                connection);
            command.Parameters.Add(new NpgsqlParameter { Value = field });
            command.Parameters.Add(new NpgsqlParameter { Value = Stored });
            (await command.ExecuteNonQueryAsync()).Should().BePositive($"{table}.{field}");
        }
    }
}
