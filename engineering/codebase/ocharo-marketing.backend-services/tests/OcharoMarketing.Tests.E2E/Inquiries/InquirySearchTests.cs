using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AwesomeAssertions;
using OcharoMarketing.Tests.E2E.Posts;
using Xunit;
using static OcharoMarketing.Tests.Support.MarketingTestIdentity;

namespace OcharoMarketing.Tests.E2E.Inquiries;

/// <summary>Covers finding an enquiry by a phone number, which stays out of every address, log and span.</summary>
[Collection(CapturedLogsCollection.Name)]
public sealed class InquirySearchTests
{
    private const string Route = "/api/marketing/inquiries";

    /// <summary>A made-up number, so any trace of it comes from this test.</summary>
    private const string Phone = "+998 00 000-00-17";

    [Fact]
    public async Task Search_ShouldFilterAndPageAsTheListDoes_ForEveryMember()
    {
        await using var host = await MarketingHost.CreateWithDatabaseAsync();
        var wanted = await SubmitAsync(host, "First reader", Phone);
        await SubmitAsync(host, "Second reader", "+998 00 000-00-18");
        await SubmitAsync(host, "Third reader", "+998 00 000-00-19");
        using var viewer = await SignedIn(host.Factory, Viewer);

        var found = await SearchAsync(viewer, new { search = Phone });
        var everything = await SearchAsync(viewer, new { });
        var second = await SearchAsync(viewer, new { search = "reader", status = "new", offset = 1, limit = 1 });
        var none = await SearchAsync(viewer, new { search = "reader", status = "closed" });
        var owned = await SearchAsync(viewer, new { search = "reader", followUp = "scheduled" });
        var list = await viewer.GetFromJsonAsync<JsonElement>($"{Route}?status=new&offset=1&limit=1");

        found.GetProperty("total").GetInt32().Should().Be(1);
        found.GetProperty("items")[0].GetProperty("id").GetString().Should().Be(wanted);
        (everything.GetProperty("total").GetInt32(), everything.GetProperty("limit").GetInt32()).Should().Be((3, 50));
        (none.GetProperty("total").GetInt32(), owned.GetProperty("total").GetInt32()).Should().Be((0, 0));
        second.EnumerateObject().Select(member => member.Name)
            .Should().Equal(list.EnumerateObject().Select(member => member.Name), "both answer the same shape");
        second.GetProperty("items").GetRawText().Should().Be(list.GetProperty("items").GetRawText());
    }

    [Fact]
    public async Task List_ShouldNoLongerReadTheSearchText_FromItsAddress()
    {
        await using var host = await MarketingHost.CreateWithDatabaseAsync();
        await SubmitAsync(host, "Reader", Phone);
        using var viewer = await SignedIn(host.Factory, Viewer);

        var list = await viewer.GetFromJsonAsync<JsonElement>($"{Route}?search=nobody");

        list.GetProperty("total").GetInt32().Should().Be(1);
    }

    [Theory]
    [InlineData("unknown", null, null)]
    [InlineData(null, "later", null)]
    [InlineData(null, null, 201)]
    public async Task Search_ShouldReturn400_WhenAFilterIsWrong(string? status, string? followUp, int? length)
    {
        await using var host = await MarketingHost.CreateWithDatabaseAsync();
        using var viewer = await SignedIn(host.Factory, Viewer);
        var search = length is { } count ? new string('9', count) : null;

        using var refused = await viewer.PostAsJsonAsync($"{Route}/search", new { status, followUp, search });

        refused.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Search_ShouldNeedAMembersSessionAndItsCsrfToken()
    {
        await using var host = await MarketingHost.CreateWithDatabaseAsync();
        using var anonymous = host.Client();
        using var outsider = await SignedIn(host.Factory, Outsider);
        using var forger = await SignedIn(host.Factory, Viewer, csrf: false);

        foreach (var (client, status) in new[]
            { (anonymous, HttpStatusCode.Unauthorized), (outsider, HttpStatusCode.Forbidden),
                (forger, HttpStatusCode.BadRequest) })
        {
            using var refused = await client.PostAsJsonAsync($"{Route}/search", new { search = Phone });
            refused.StatusCode.Should().Be(status);
        }
    }

    [Fact]
    public async Task Search_ShouldLeaveItsTextInNoLogOrSpan()
    {
        using var telemetry = new CapturedTelemetry();
        await using var host = await MarketingHost.CreateAsync(
            new Dictionary<string, string?>(), configure: telemetry.Attach);
        using var viewer = await SignedIn(host.Factory, Viewer);
        const string control = "control-in-the-address";

        await SearchAsync(viewer, new { search = Phone });
        using var refused = await viewer.PostAsJsonAsync(
            $"{Route}/search", new { search = Phone + new string('9', 200) });
        using var listed = await viewer.GetAsync($"{Route}?search={control}");

        refused.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        telemetry.Lines.Should().Contain(line => line.Contains(control), "an address is logged, so the capture works");
        telemetry.Lines.Should().Contain(line => line.Contains("ILIKE"), "the search's own SQL is logged");
        telemetry.Spans.Should().Contain(span => span.Contains("api/marketing/inquiries/search"));
        telemetry.Lines.Should().NotContain(line => line.Contains(Phone));
        telemetry.Spans.Should().NotContain(span => span.Contains(Phone));
    }

    [Fact]
    public async Task Get_ShouldAnswerOneEnquiry_And404ForAnUnknownOne()
    {
        await using var host = await MarketingHost.CreateWithDatabaseAsync();
        var id = await SubmitAsync(host, "Reader", Phone);
        using var viewer = await SignedIn(host.Factory, Viewer);
        using var anonymous = host.Client();

        var inquiry = await PostHost.ReadAsync(await viewer.GetAsync($"{Route}/{id}"));
        var listed = await viewer.GetFromJsonAsync<JsonElement>(Route);
        var unknown = await PostHost.ReadAsync(await viewer.GetAsync($"{Route}/missing"), HttpStatusCode.NotFound);
        using var refused = await anonymous.GetAsync($"{Route}/{id}");

        inquiry.GetRawText().Should().Be(listed.GetProperty("items")[0].GetRawText(), "the list answers the same item");
        unknown.GetProperty("detail").GetString().Should().Be("Enquiry not found.");
        refused.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    private static async Task<JsonElement> SearchAsync(HttpClient client, object body) =>
        await PostHost.ReadAsync(await client.PostAsJsonAsync($"{Route}/search", body));

    /// <summary>Sends an enquiry by phone through the public form and returns its reference.</summary>
    private static async Task<string> SubmitAsync(MarketingHost host, string name, string phone)
    {
        using var visitor = host.Client();
        var saved = await PostHost.ReadAsync(
            await visitor.PostAsJsonAsync("/api/public/inquiries", new
            {
                submissionId = Guid.NewGuid(),
                name,
                contactMethod = "phone",
                contact = phone,
                message = "Is it still available?",
                sourcePath = "/journal/",
                consent = true,
                website = "",
            }),
            HttpStatusCode.Accepted);
        return saved.GetProperty("reference").GetString()!;
    }
}
