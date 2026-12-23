using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.DependencyInjection;
using WoD.Sdk.Beta.Be.Http.Auth.OAuth2;

namespace OcharoBlog.Tests.E2E;

/// <summary>The service token Blog names itself with to Marketing, and an enquiry that goes on without one.</summary>
public sealed class InquiryCredentialTests
{
    private const string Route = "/api/public/inquiries";

    [Fact]
    public async Task Submit_ShouldCarryBlogsOwnToken_WhenIdentityGrantsOne()
    {
        var rig = new Rig(() => new(HttpStatusCode.OK)
        {
            Content = JsonContent.Create(new { access_token = "relay-token", expires_in = 300 }),
        });
        await using var host = rig.Host();
        using var client = host.Client();

        using var first = await client.PostAsJsonAsync(Route, new { submissionId = "test" });
        using var second = await client.PostAsJsonAsync(Route, new { submissionId = "test" });

        first.StatusCode.Should().Be(HttpStatusCode.Accepted);
        second.StatusCode.Should().Be(HttpStatusCode.Accepted);
        rig.Credentials.Should().HaveCount(2)
            .And.AllSatisfy(value => value.Should().Be(new AuthenticationHeaderValue("Bearer", "relay-token")));
        var asked = QueryHelpers.ParseQuery(rig.TokenRequests.Should().ContainSingle().Subject);
        asked["grant_type"].ToString().Should().Be("client_credentials");
        asked["client_id"].ToString().Should().Be("editorial");
        asked["resource"].ToString().Should().Be("https://receiver.test/");
        asked["scope"].ToString().Should().Be("marketing.inquiries.relay");
    }

    [Theory]
    [InlineData("refused")]
    [InlineData("down")]
    [InlineData("empty")]
    public async Task Submit_ShouldGoOnUnnamed_WhenIdentityGivesNoToken(string failure)
    {
        var logs = new CapturedLogs();
        var rig = new Rig(() => failure switch
        {
            "refused" => new(HttpStatusCode.BadRequest)
                { Content = JsonContent.Create(new { error = "invalid_scope" }) },
            "empty" => new(HttpStatusCode.OK) { Content = JsonContent.Create(new { }) },
            _ => throw new HttpRequestException("No connection could be made."),
        });
        await using var host = rig.Host(logs);
        using var client = host.Client();

        using var response = await client.PostAsJsonAsync(Route, new { submissionId = "test" });

        response.StatusCode.Should().Be(HttpStatusCode.Accepted);
        rig.Credentials.Should().ContainSingle().Which.Should().BeNull();
        logs.Warnings.Should().ContainSingle(line => line.Contains("Identity gave no token for Marketing"));
    }

    [Fact]
    public async Task Submit_ShouldAskForNoToken_WhenBlogHasNoSecret()
    {
        var logs = new CapturedLogs();
        var rig = new Rig(() => new(HttpStatusCode.InternalServerError));
        await using var host = rig.Host(logs, secret: null);
        using var client = host.Client();

        using var response = await client.PostAsJsonAsync(Route, new { submissionId = "test" });

        response.StatusCode.Should().Be(HttpStatusCode.Accepted);
        rig.Credentials.Should().ContainSingle().Which.Should().BeNull();
        rig.TokenRequests.Should().BeEmpty();
        logs.Warnings.Should().NotContain(line => line.Contains("Marketing"));
    }

    /// <summary>A Marketing that accepts and an Identity that answers as told, both keeping their requests.</summary>
    private sealed class Rig(Func<HttpResponseMessage> token)
    {
        public ConcurrentQueue<AuthenticationHeaderValue?> Credentials { get; } = new();
        public ConcurrentQueue<string> TokenRequests { get; } = new();

        public EditorialHost Host(CapturedLogs? logs = null, string? secret = "test-only-secret") =>
            EditorialHost.Create(
                new Dictionary<string, string?>
                {
                    ["Blog:MarketingBaseUrl"] = "https://receiver.test",
                    ["Identity:Client:ClientSecret"] = secret,
                },
                logs,
                services =>
                {
                    services.AddHttpClient("ocharo-inquiries")
                        .ConfigurePrimaryHttpMessageHandler(() => new Stub(request =>
                        {
                            Credentials.Enqueue(request.Headers.Authorization);
                            return new(HttpStatusCode.Accepted)
                            {
                                Content = JsonContent.Create(new { reference = "receipt-1" }),
                            };
                        }));
                    services.AddHttpClient(OAuth2HttpClientNames.TokenEndpoint)
                        .ConfigurePrimaryHttpMessageHandler(() => new Stub(request =>
                        {
                            TokenRequests.Enqueue(request.Content!.ReadAsStringAsync().GetAwaiter().GetResult());
                            return token();
                        }));
                });
    }

    private sealed class Stub(Func<HttpRequestMessage, HttpResponseMessage> answer) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) =>
            Task.FromResult(answer(request));
    }
}
