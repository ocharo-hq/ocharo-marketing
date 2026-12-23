using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;

namespace OcharoBlog.Tests.E2E;

/// <summary>The public enquiry route through the host: what of Marketing's answer reaches the visitor.</summary>
public sealed class InquiryEndpointTests
{
    private const string Route = "/api/public/inquiries";

    [Fact]
    public async Task Submit_ShouldKeepValidationAndHeadersButNoCookies_WhenTheReceiverRefuses()
    {
        var upstream = Problem(HttpStatusCode.UnprocessableEntity, new
        {
            type = "https://example.test/problems/validation", title = "Check the enquiry", status = 422,
            detail = "Enter a contact address.", traceId = "marketing-trace", requestId = "marketing-request",
            code = "Validation", secret = "private-token",
            errors = new Dictionary<string, string[]> { ["contact"] = ["Contact is required."] },
        });
        upstream.Headers.RetryAfter = new(TimeSpan.FromSeconds(12));
        upstream.Headers.WwwAuthenticate.ParseAdd("Bearer realm=\"enquiries\"");
        upstream.Content.Headers.Allow.Add("POST");
        upstream.Headers.TryAddWithoutValidation("Set-Cookie", "secret=private-token");
        await using var host = RelayHost(new StaticReceiver(upstream));
        using var client = host.Client();
        client.DefaultRequestHeaders.Accept.ParseAdd("text/html");

        using var response = await client.PostAsJsonAsync(Route, new { submissionId = "test" });
        var text = await response.Content.ReadAsStringAsync();
        var body = JsonDocument.Parse(text).RootElement;

        response.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        (response.Content.Headers.ContentType?.MediaType).Should().Be("application/problem+json");
        (response.Headers.RetryAfter?.Delta).Should().Be(TimeSpan.FromSeconds(12));
        response.Headers.WwwAuthenticate.ToString().Should().Be("Bearer realm=\"enquiries\"");
        response.Content.Headers.Allow.Should().Equal("POST");
        response.Headers.Contains("Set-Cookie").Should().BeFalse();
        body.GetProperty("detail").GetString().Should().Be("Enter a contact address.");
        body.GetProperty("errors").GetProperty("contact")[0].GetString().Should().Be("Contact is required.");
        body.GetProperty("code").GetString().Should().Be("Validation");
        body.GetProperty("upstreamTraceId").GetString().Should().Be("marketing-trace");
        body.GetProperty("upstreamRequestId").GetString().Should().Be("marketing-request");
        body.GetProperty("traceId").GetString().Should().NotBe("marketing-trace");
        body.GetProperty("instance").GetString().Should().Be(Route);
        text.Should().NotContain("private");
    }

    [Fact]
    public async Task Submit_ShouldStripInternalDetails_WhenTheReceiverFails()
    {
        var upstream = Problem(HttpStatusCode.ServiceUnavailable, new
        {
            type = "https://private.internal/fail", title = "private-database", status = 503,
            detail = "private-password SQL stacktrace", traceId = "safe-trace", requestId = "safe-request",
            stack = "private-stack", code = "private-secret",
            errors = new Dictionary<string, string[]> { ["sql"] = ["private-password"] },
        });
        upstream.Headers.RetryAfter = new(TimeSpan.FromSeconds(30));
        await using var host = RelayHost(new StaticReceiver(upstream));
        using var client = host.Client();

        using var response = await client.PostAsJsonAsync(Route, new { submissionId = "test" });
        var text = await response.Content.ReadAsStringAsync();
        var body = JsonDocument.Parse(text).RootElement;

        response.StatusCode.Should().Be(HttpStatusCode.ServiceUnavailable);
        (response.Headers.RetryAfter?.Delta).Should().Be(TimeSpan.FromSeconds(30));
        body.GetProperty("type").GetString().Should().Be("about:blank");
        body.GetProperty("title").GetString().Should().Be("Service Unavailable");
        body.GetProperty("detail").GetString().Should().Contain("may already be saved");
        body.GetProperty("upstreamTraceId").GetString().Should().Be("safe-trace");
        text.Should().NotContain("private");
    }

    [Theory]
    [InlineData("text/html", "<html>private-stack</html>")]
    [InlineData("application/problem+json", "{broken")]
    [InlineData("application/problem+json", "{\"type\":\"about:blank\",\"title\":\"private-detail\",\"status\":200}")]
    [InlineData(
        "application/problem+json",
        "{\"type\":\"about:blank\",\"title\":\"private-detail\",\"status\":\"400\"}")]
    public async Task Submit_ShouldAnswerASafeProblem_WhenTheReceiverErrorIsNonstandard(string contentType, string body)
    {
        var upstream = new HttpResponseMessage(HttpStatusCode.BadRequest) { Content = new StringContent(body) };
        upstream.Content.Headers.ContentType = new(contentType);
        await using var host = RelayHost(new StaticReceiver(upstream));
        using var client = host.Client();

        using var response = await client.PostAsJsonAsync(Route, new { submissionId = "test" });
        var text = await response.Content.ReadAsStringAsync();

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        JsonDocument.Parse(text).RootElement.GetProperty("status").GetInt32().Should().Be(400);
        text.Should().NotContain("private");
    }

    [Fact]
    public async Task Submit_ShouldAnswer503_WhenNoReceiverIsConfigured()
    {
        await using var host = EditorialHost.Create(new Dictionary<string, string?>());
        using var client = host.Client();

        using var response = await client.PostAsJsonAsync(Route, new { submissionId = "test" });
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();

        response.StatusCode.Should().Be(HttpStatusCode.ServiceUnavailable);
        response.Headers.CacheControl!.NoStore.Should().BeTrue();
        body.GetProperty("detail").GetString()
            .Should()
            .Be("Enquiries are unavailable. Use Ocharo's listed contact channels.");
    }

    [Theory]
    [InlineData(false, "/api/public/inquiries")]
    [InlineData(true, "/api/public/inquiries")]
    [InlineData(true, "/API/PUBLIC/INQUIRIES")]
    public async Task Submit_ShouldAcceptAnEnquiry_WhenAnonymousOrSignedInWithoutACsrfToken(bool session, string path)
    {
        const string body = "{\"reference\":\"receipt-42\",\"duplicate\":true}";
        await using var host = RelayHost(Accepting(body));
        using var client = session ? EditorialSignIn.Client(host.Factory, EditorialSignIn.Owner, csrf: false)
            : host.Client();

        using var response = await client.PostAsJsonAsync(path, new { submissionId = "test" });

        response.StatusCode.Should().Be(HttpStatusCode.Accepted);
        (response.Content.Headers.ContentType?.MediaType).Should().Be("application/json");
        (await response.Content.ReadAsStringAsync()).Should().Be(body);
        response.Headers.CacheControl!.NoStore.Should().BeTrue();
    }

    [Theory]
    [InlineData("https://evil.example", "/api/public/inquiries")]
    [InlineData("https://evil.example", "/API/PUBLIC/INQUIRIES")]
    [InlineData("http://localhost", "/api/public/inquiries")]
    [InlineData("null", "/api/public/inquiries")]
    public async Task Submit_ShouldReturn403_WhenTheEnquiryIsCrossOrigin(string origin, string path)
    {
        var receiver = Accepting("{}");
        await using var host = RelayHost(receiver);
        using var client = host.Client();
        using var request = new HttpRequestMessage(HttpMethod.Post, path)
            { Content = JsonContent.Create(new { submissionId = "test" }) };
        request.Headers.Add("Origin", origin);

        using var response = await client.SendAsync(request);

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        receiver.Calls.Should().Be(0);
    }

    // https://localhost:8284 is the local Vite origin, which a local run trusts through appsettings.Local.json.
    [Theory]
    [InlineData("https://localhost")]
    [InlineData("https://localhost:8284")]
    public async Task Submit_ShouldAcceptAnEnquiry_WhenItComesFromThisOrATrustedOrigin(string origin)
    {
        await using var host = RelayHost(Accepting("{\"reference\":\"receipt-42\"}"));
        using var client = host.Client();
        using var request = new HttpRequestMessage(HttpMethod.Post, Route)
            { Content = JsonContent.Create(new { submissionId = "test" }) };
        request.Headers.Add("Origin", origin);

        using var response = await client.SendAsync(request);

        response.StatusCode.Should().Be(HttpStatusCode.Accepted);
    }

    private static StaticReceiver Accepting(string body) =>
        new(new(HttpStatusCode.Accepted) { Content = new StringContent(body) });

    private static HttpResponseMessage Problem(HttpStatusCode status, object body)
    {
        var response = new HttpResponseMessage(status) { Content = JsonContent.Create(body) };
        response.Content.Headers.ContentType = new("application/problem+json");
        return response;
    }

    private static EditorialHost RelayHost(HttpMessageHandler receiver) => EditorialHost.Create(
        new Dictionary<string, string?>
        {
            ["Blog:MarketingBaseUrl"] = "https://receiver.test", ["Blog:TrustedOrigins:0"] = "https://localhost:8284",
        },
        services: collection =>
            collection.AddHttpClient("ocharo-inquiries").ConfigurePrimaryHttpMessageHandler(() => receiver));

    /// <summary>Answers the one enquiry a test sends.</summary>
    private sealed class StaticReceiver(HttpResponseMessage response) : HttpMessageHandler
    {
        public int Calls { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Calls++;
            return Task.FromResult(response);
        }
    }
}
