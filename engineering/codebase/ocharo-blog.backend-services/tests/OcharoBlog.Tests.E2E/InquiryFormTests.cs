using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OcharoBlog.Application.Blog.Services;

namespace OcharoBlog.Tests.E2E;

/// <summary>The enquiry form in a browser that runs no script.</summary>
public sealed partial class InquiryFormTests
{
    private const string Route = "/api/public/inquiries";
    private const string Piece = "/catalogue/pieces/nimcha/";

    [Fact]
    public async Task Form_ShouldPostItsFieldsAndShowTheReference_WhenThePageRunsNoScript()
    {
        var receiver = new Receiver { Answer = Json(HttpStatusCode.Accepted, new { reference = "receipt-42" }) };
        await using var host = Host(receiver);
        using var client = host.Client();
        var page = await client.GetStringAsync(Piece);
        var form = Form(page);
        var fields = Fields(form);
        fields["name"] = "Nodira";
        fields["contact"] = "@nodira";
        fields["contactMethod"] = "telegram";
        fields["message"] = "First line\r\nSecond line";
        fields["consent"] = "true";

        using var response = await PostAsync(client, fields);
        var answer = await response.Content.ReadAsStringAsync();
        using var sent = JsonDocument.Parse(receiver.Bodies.Should().ContainSingle().Subject);

        form.Should().Contain("method=\"post\"").And.Contain($"action=\"{Route}\"");
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (response.Content.Headers.ContentType?.MediaType).Should().Be("text/html");
        (response.Headers.CacheControl?.NoStore).Should().BeTrue();
        answer.Should().Contain("Your enquiry is saved").And.Contain("receipt-42").And.NotContain("data-inquiry");
        sent.RootElement.GetProperty("submissionId").GetGuid().Should().NotBeEmpty();
        sent.RootElement.GetProperty("productId").GetString().Should().Be("nimcha");
        sent.RootElement.GetProperty("sourcePath").GetString().Should().Be(Piece);
        sent.RootElement.GetProperty("message").GetString().Should().Be("First line\nSecond line");
        sent.RootElement.GetProperty("consent").GetBoolean().Should().BeTrue();
        sent.RootElement.GetProperty("website").GetString().Should().BeNullOrEmpty();
    }

    [Fact]
    public async Task Form_ShouldComeBackFilledWithAFreshId_WhenTheEnquiryIsRefused()
    {
        var receiver = new Receiver { Answer = Problem(400, "Enter a phone number with its country code.") };
        await using var host = Host(receiver);
        using var client = host.Client();
        var fields = Fields(Form(await client.GetStringAsync(Piece)));
        fields["name"] = "Nodira \"<b>";
        fields["contact"] = "12";
        fields["contactMethod"] = "phone";

        using var response = await PostAsync(client, fields);
        var answer = await response.Content.ReadAsStringAsync();
        var again = Fields(Form(answer));

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        answer.Should().Contain("Your enquiry was not sent").And.Contain("Enter a phone number with its country code.");
        answer.Should().NotContain("<b>").And.Contain("<option value=\"phone\" selected>");
        again["name"].Should().Be("Nodira \"<b>");
        again["contact"].Should().Be("12");
        again["message"].Should().Be(fields["message"]);
        again["sourcePath"].Should().Be(Piece);
        again["submissionId"].Should().NotBe(fields["submissionId"]).And.MatchRegex("^[0-9a-f-]{36}$");
    }

    [Fact]
    public async Task Form_ShouldKeepItsId_WhenTheEnquiryMayAlreadyBeSaved()
    {
        await using var host = Host(new Receiver { Answer = () => throw new HttpRequestException("Lost.") });
        using var client = host.Client();
        var fields = Fields(Form(await client.GetStringAsync(Piece)));

        using var response = await PostAsync(client, fields);
        var answer = await response.Content.ReadAsStringAsync();

        response.StatusCode.Should().Be(HttpStatusCode.ServiceUnavailable);
        answer.Should().Contain("Your enquiry may already be saved.");
        Fields(Form(answer))["submissionId"].Should().Be(fields["submissionId"]);
    }

    [Fact]
    public async Task Form_ShouldBeAnsweredWithAPage_WhenItsConnectionSentTooMany()
    {
        await using var host = Host(new Receiver { Answer = Json(HttpStatusCode.Accepted, new { reference = "r" }) });
        using var client = host.Client();
        var fields = Fields(Form(await client.GetStringAsync(Piece)));
        for (var sent = 0; sent < 6; sent++)
        {
            using var accepted = await PostAsync(client, fields);
            accepted.StatusCode.Should().Be(HttpStatusCode.OK);
        }

        using var refused = await PostAsync(client, fields);
        var answer = await refused.Content.ReadAsStringAsync();

        refused.StatusCode.Should().Be(HttpStatusCode.TooManyRequests);
        (refused.Content.Headers.ContentType?.MediaType).Should().Be("text/html");
        (refused.Headers.RetryAfter?.Delta).Should().BeGreaterThan(TimeSpan.Zero);
        answer.Should().Contain("<!doctype html>").And.Contain("Too many enquiries from your connection.");
    }

    [Fact]
    public async Task Form_ShouldNameThePreview_WhenAnEditorOpensOne()
    {
        await using var host = Host(new Receiver { Answer = Json(HttpStatusCode.Accepted, new { }) });
        using var owner = EditorialSignIn.Client(host.Factory, EditorialSignIn.Owner);

        var preview = await owner.GetStringAsync("/preview/apps" + Piece);

        // Marketing takes public pages only, so an editor's trial never becomes an enquiry.
        Fields(Form(preview))["sourcePath"].Should().Be("/preview/apps" + Piece);
    }

    [Fact]
    public async Task Submit_ShouldLimitAWholeIPv6Connection_WhenItsAddressesShareTheFirst64Bits()
    {
        await using var host = Host(new Receiver { Answer = Json(HttpStatusCode.Accepted, new { reference = "r" }) });
        using var client = host.Client();
        for (var sent = 1; sent <= 6; sent++)
        {
            using var accepted = await SendAsync(client, $"2001:db8:1:2::{sent}");
            accepted.StatusCode.Should().Be(HttpStatusCode.Accepted);
        }

        using var sameConnection = await SendAsync(client, "2001:db8:1:2:ffff::7");
        using var otherConnection = await SendAsync(client, "2001:db8:1:3::1");
        using var mapped = await SendAsync(client, "::ffff:203.0.113.7");
        using var otherMapped = await SendAsync(client, "::ffff:203.0.113.8");

        sameConnection.StatusCode.Should().Be(HttpStatusCode.TooManyRequests);
        otherConnection.StatusCode.Should().Be(HttpStatusCode.Accepted);
        mapped.StatusCode.Should().Be(HttpStatusCode.Accepted);
        otherMapped.StatusCode.Should().Be(HttpStatusCode.Accepted);
    }

    [Fact]
    public async Task Submit_ShouldLimitAnIPv4Visitor_WhenTheSocketMapsItsAddress()
    {
        await using var host = Host(new Receiver { Answer = Json(HttpStatusCode.Accepted, new { reference = "r" }) });
        using var client = host.Client();
        for (var sent = 0; sent < 6; sent++) (await SendAsync(client, "203.0.113.7")).Dispose();

        using var mapped = await SendAsync(client, "::ffff:203.0.113.7");

        mapped.StatusCode.Should().Be(HttpStatusCode.TooManyRequests);
    }

    private const string PeerHeader = "X-Test-Peer";

    private static async Task<HttpResponseMessage> SendAsync(HttpClient client, string peer)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, Route)
            { Content = JsonContent.Create(new { submissionId = "test" }) };
        request.Headers.Add(PeerHeader, peer);
        return await client.SendAsync(request);
    }

    private static async Task<HttpResponseMessage> PostAsync(HttpClient client, Dictionary<string, string> fields)
    {
        using var content = new FormUrlEncodedContent(fields);
        return await client.PostAsync(Route, content);
    }

    private static string Form(string page)
    {
        var form = InquiryForm().Match(page);
        form.Success.Should().BeTrue(page);
        return form.Value;
    }

    /// <summary>Reads what a browser would send of a form its visitor left as it came.</summary>
    private static Dictionary<string, string> Fields(string form)
    {
        var fields = Input().Matches(form)
            .Where(input => !input.Value.Contains("type=\"checkbox\"", StringComparison.Ordinal))
            .ToDictionary(input => Attribute(input.Value, "name"), input => Attribute(input.Value, "value"));
        var message = Message().Match(form);
        fields["message"] = WebUtility.HtmlDecode(message.Groups["text"].Value);
        fields["contactMethod"] = "telegram";
        return fields;
    }

    private static string Attribute(string element, string name)
    {
        var found = Regex.Match(element, $" {name}=\"(?<value>[^\"]*)\"");
        return WebUtility.HtmlDecode(found.Groups["value"].Value);
    }

    private static Func<HttpResponseMessage> Json(HttpStatusCode status, object body)
    {
        return () => new HttpResponseMessage(status) { Content = JsonContent.Create(body) };
    }

    private static Func<HttpResponseMessage> Problem(int status, string detail)
    {
        return Json((HttpStatusCode)status, new { type = "about:blank", title = "Refused", status, detail });
    }

    private static EditorialHost Host(Receiver receiver)
    {
        return EditorialHost.Create(
            new Dictionary<string, string?> { ["Blog:MarketingBaseUrl"] = "https://receiver.test" },
            services: services =>
            {
                services.AddSingleton<IStartupFilter, PeerAddress>();
                services.Replace(
                    ServiceDescriptor.Singleton<ICatalogueFeed>(new StubCatalogueFeed(StubCatalogueFeed.Nimcha)));
                services.AddHttpClient("ocharo-inquiries").ConfigurePrimaryHttpMessageHandler(() => receiver);
            });
    }

    [GeneratedRegex("<form class=\"enquiry-form\".*?</form>", RegexOptions.Singleline)]
    private static partial Regex InquiryForm();

    [GeneratedRegex("<input [^>]*>")]
    private static partial Regex Input();

    [GeneratedRegex("<textarea [^>]*>(?<text>[^<]*)</textarea>")]
    private static partial Regex Message();

    /// <summary>Represents Marketing: keeps what it was sent and gives the answer the test set.</summary>
    private sealed class Receiver : HttpMessageHandler
    {
        public required Func<HttpResponseMessage> Answer { get; init; }

        public List<string> Bodies { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Bodies.Add(await request.Content!.ReadAsStringAsync(ct));
            return Answer();
        }
    }

    /// <summary>Sets the socket peer from <see cref="PeerHeader"/>; the test server has none of its own.</summary>
    private sealed class PeerAddress : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            app.Use((context, pipeline) =>
            {
                if (IPAddress.TryParse(context.Request.Headers[PeerHeader].ToString(), out var peer))
                    context.Connection.RemoteIpAddress = peer;
                return pipeline(context);
            });
            next(app);
        };
    }
}
