using System.Net;
using System.Text;
using System.Text.Json;
using AwesomeAssertions;
using OcharoMarketing.Tests.E2E.Posts;
using OcharoMarketing.Tests.Support;
using Xunit;

namespace OcharoMarketing.Tests.E2E.Core;

/// <summary>Characters neither PostgreSQL nor JSON can hold: NUL, and half of a surrogate pair.</summary>
public sealed class ForbiddenTextTests
{
    private const string Root = "/api/marketing/";

    private const string Draft =
        """
        "operationId":"0b8f1f0e-6c1c-4d0b-9f3e-0d6b1c8f9a01","productId":"nimcha","presetId":"t02-bone",
        "locale":"en","channels":["telegram"]
        """;

    [Theory]
    [InlineData("\\u0000", "U+0000")]
    [InlineData("\\ud83e", "U+D83E")]
    [InlineData("\\uddf5", "U+DDF5")]
    public async Task Save_ShouldNameTheFieldAndTheCharacter_WhenACaptionHoldsOne(string escape, string named)
    {
        await using var host = await PostHost.CreateAsync();
        using var client = await host.SignedInAsync(MarketingTestIdentity.Owner);

        var problem = await RefusedAsync(
            client, "POST", "drafts", $$"""{ {{Draft}},"title":"A post","caption":"Ipak{{escape}} nimcha"}""");

        var field = problem.GetProperty("errors").EnumerateObject().Should().ContainSingle().Which;
        field.Name.Should().EndWithEquivalentOf("caption");
        field.Value[0].GetString().Should().Contain(named).And.Contain("Remove it");
        problem.GetRawText().Should().NotContain("nimcha", "the answer repeats none of the text");
    }

    [Theory]
    [InlineData("POST", "drafts", "\"title\":\"A~post\",\"caption\":\"Words\"," + Draft)]
    [InlineData("PUT", "drafts/any", "\"title\":\"A post\",\"caption\":\"W~ords\"," + Draft)]
    [InlineData("PUT", "operations/channels/telegram", "\"audience\":\"~\"")]
    [InlineData("POST", "operations/observations", "\"evidenceNote\":\"~\"")]
    [InlineData("PUT", "inquiries/any", "\"note\":\"Called~\"")]
    [InlineData("PUT", "automation", "\"captionTemplates\":{\"vest\":\"~\"}")]
    [InlineData("PUT", "automation", "\"captionTemplates\":{\"~\":\"vest\"}")]
    [InlineData("POST", "source-analysis/any/review", "\"text\":\"~\",\"expectedRevision\":2")]
    [InlineData("POST", "assist/text", "\"prompt\":\"~\"")]
    public async Task Save_ShouldAnswer400_WhereverTheTextStands(string method, string route, string fields)
    {
        await using var host = await PostHost.CreateAsync();
        using var client = await host.SignedInAsync(MarketingTestIdentity.Owner);

        var problem = await RefusedAsync(client, method, route, $"{{{fields.Replace("~", "\\u0000")}}}");

        problem.GetProperty("errors").GetRawText().Should().Contain("U+0000");
    }

    [Theory]
    [InlineData("Taken at~ home", "front.png")]
    [InlineData("Taken at home", "fro~nt.png")]
    public async Task Upload_ShouldAnswer400_WhenItsSourceOrFileNameHoldsOne(string source, string fileName)
    {
        await using var host = await PostHost.CreateAsync();
        using var client = await host.SignedInAsync(MarketingTestIdentity.Owner);
        using var file = new ByteArrayContent(CardFixtures.Image(true).Bytes);
        file.Headers.ContentDisposition = new("form-data")
        {
            Name = "file",
            FileNameStar = fileName.Replace('~', '\0'),
        };
        using var form = new MultipartFormDataContent
        {
            file,
            { new StringContent(source.Replace('~', '\0')), "provenance" },
            { new StringContent(Guid.NewGuid().ToString()), "operationId" },
        };

        var problem = await PostHost.ReadAsync(
            await client.PostAsync(Root + "assets", form), HttpStatusCode.BadRequest);

        problem.GetProperty("detail").GetString().Should().Contain("U+0000");
    }

    [Fact]
    public async Task Search_ShouldAnswer400_WhenItHoldsOne()
    {
        await using var host = await PostHost.CreateAsync();
        using var client = await host.SignedInAsync(MarketingTestIdentity.Owner);

        var problem = await PostHost.ReadAsync(
            await client.GetAsync(Root + "drafts?searchText=nim%00cha"), HttpStatusCode.BadRequest);

        problem.GetProperty("detail").GetString().Should().Contain("cannot be stored");
    }

    [Fact]
    public async Task Save_ShouldKeepWholePairsAndOtherControls()
    {
        await using var host = await PostHost.CreateAsync();
        using var client = await host.SignedInAsync(MarketingTestIdentity.Owner);
        var body = $$"""{ {{Draft}},"title":"A post","caption":"Ipak \ud83e\uddf5\u000b va adras"}""";

        var draft = await PostHost.ReadAsync(await SendAsync(client, "POST", "drafts", body));

        draft.GetProperty("caption").GetString().Should().Be("Ipak \U0001f9f5\u000b va adras");
    }

    private static async Task<JsonElement> RefusedAsync(HttpClient client, string method, string route, string body) =>
        await PostHost.ReadAsync(await SendAsync(client, method, route, body), HttpStatusCode.BadRequest);

    private static async Task<HttpResponseMessage> SendAsync(
        HttpClient client, string method, string route, string body)
    {
        using var request = new HttpRequestMessage(new HttpMethod(method), Root + route)
        {
            Content = new StringContent(body, Encoding.UTF8, "application/json"),
        };
        return await client.SendAsync(request);
    }
}
