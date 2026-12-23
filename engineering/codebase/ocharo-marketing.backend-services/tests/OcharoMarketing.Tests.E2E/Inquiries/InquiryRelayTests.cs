using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using AwesomeAssertions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using OcharoMarketing.Api.Access;
using OcharoMarketing.Api.Inquiries.RateLimits;
using WoD.Sdk.Beta.Be.Http.Auth.OAuth2;
using WoD.Sdk.Beta.Be.Http.Auth.OAuth2ClientCredentials;
using WoD.Sdk.Beta.Be.Identity.Testing;
using Xunit;
using static OcharoMarketing.Tests.Support.MarketingTestIdentity;

namespace OcharoMarketing.Tests.E2E.Inquiries;

/// <summary>Covers the relay's own token: it earns a wider budget, and any other token is counted by address.</summary>
public sealed class InquiryRelayTests
{
    private const string Route = "/api/public/inquiries";
    private const string Marketing = "https://marketing.test/";

    [Fact]
    public async Task Relay_ShouldSendSixtyEnquiriesAMinute_WithoutSpendingAVisitorsBudget()
    {
        using var issuer = new FakeTokenIssuer();
        await using var host = await HostAsync(issuer);
        using var visitor = host.Client();
        var token = issuer.IssueServiceToken(InquiryRelay.ClientId, Marketing, InquiryRelay.Scope);

        for (var sent = 0; sent < InquiryRateLimitPolicy.RelayLimit; sent++)
            (await SendAsync(visitor, token)).Should().Be(HttpStatusCode.BadRequest, $"enquiry {sent + 1} is read");
        (await SendAsync(visitor, token)).Should().Be(HttpStatusCode.TooManyRequests);

        for (var sent = 0; sent < InquiryRateLimitPolicy.AddressLimit; sent++)
            (await SendAsync(visitor, null)).Should().Be(HttpStatusCode.BadRequest);
        (await SendAsync(visitor, null)).Should().Be(HttpStatusCode.TooManyRequests);
    }

    [Fact]
    public async Task AnyOtherToken_ShouldCountByAddress_AndNeverAnswer401()
    {
        using var issuer = new FakeTokenIssuer();
        using var stranger = new FakeTokenIssuer();
        using var past = new FakeTokenIssuer(clock: new FakeTimeProvider(DateTimeOffset.UtcNow.AddHours(-1)));
        await using var host = await HostAsync(issuer);
        using var visitor = host.Client();
        var person = new FakePerson
        {
            Id = Guid.NewGuid(), OrganizationId = Organization, Role = "owner", Permissions = ["marketing:edit"],
            SessionId = Guid.NewGuid(),
        };
        string?[] refused =
        [
            null,
            "not-a-token",
            stranger.IssueServiceToken(InquiryRelay.ClientId, Marketing, InquiryRelay.Scope),
            past.IssueServiceToken(InquiryRelay.ClientId, Marketing, InquiryRelay.Scope),
            issuer.IssueServiceToken(InquiryRelay.ClientId, "https://elsewhere.test/", InquiryRelay.Scope),
            issuer.IssueServiceToken("studio", Marketing, InquiryRelay.Scope),
            issuer.IssueServiceToken(InquiryRelay.ClientId, Marketing, "marketing.read"),
            issuer.IssuePersonToken(person, Marketing, InquiryRelay.ClientId, InquiryRelay.Scope),
        ];
        refused.Should().HaveCount(InquiryRateLimitPolicy.AddressLimit);

        for (var index = 0; index < refused.Length; index++)
            (await SendAsync(visitor, refused[index])).Should().Be(HttpStatusCode.BadRequest, $"token {index} is read");

        // Eight requests, one budget: each of them was counted by the address.
        (await SendAsync(visitor, "not-a-token")).Should().Be(HttpStatusCode.TooManyRequests);
    }

    [Fact]
    public async Task Enquiry_ShouldBeSaved_WhenIdentityCannotBeReachedToCheckTheToken()
    {
        using var issuer = new FakeTokenIssuer("https://127.0.0.1:1/");
        await using var host = await MarketingHost.CreateAsync(new Dictionary<string, string?>(), configure: builder =>
        {
            builder.UseSetting("Identity:Resource:Uri", Marketing);
            builder.UseSetting("Identity:Client:Authority", "https://127.0.0.1:1/");
        });
        using var visitor = host.Client();
        var token = issuer.IssueServiceToken(InquiryRelay.ClientId, Marketing, InquiryRelay.Scope);

        (await SendAsync(visitor, token, Inquiry())).Should().Be(HttpStatusCode.Accepted);
    }

    [Fact]
    public async Task Enquiry_ShouldBeSaved_WhenMarketingTakesNoServiceToken()
    {
        await using var host = await MarketingHost.CreateWithDatabaseAsync();
        using var visitor = host.Client();

        (await SendAsync(visitor, "not-a-token", Inquiry())).Should().Be(HttpStatusCode.Accepted);
    }

    /// <summary>Runs Editorial's own token client (client credentials, one resource) against the pair.</summary>
    [Fact]
    public async Task EditorialsTokenClient_ShouldEarnTheRelaysBudget()
    {
        using var issuer = new FakeTokenIssuer();
        // Identity's tokens list every scope the client may use on the resource, whatever was asked.
        issuer.ResourceScopes[Marketing] = [InquiryRelay.Scope];
        await using var host = await HostAsync(issuer);
        var services = new ServiceCollection();
        services.AddHttpClient(OAuth2HttpClientNames.TokenEndpoint)
            .ConfigurePrimaryHttpMessageHandler(issuer.CreateTokenEndpointHandler);
        services.AddHttpClient("marketing", client => client.BaseAddress = new Uri("https://localhost"))
            .ConfigurePrimaryHttpMessageHandler(() => host.Factory.Server.CreateHandler())
            .AddOAuth2ClientCredentials(options =>
            {
                options.TokenEndpoint = new Uri("https://identity.test/connect/token");
                options.ClientId = InquiryRelay.ClientId;
                options.ClientSecret = "test-only";
                options.Resource = Marketing;
            });
        await using var provider = services.BuildServiceProvider();
        using var editorial = provider.GetRequiredService<IHttpClientFactory>().CreateClient("marketing");

        for (var sent = 0; sent <= InquiryRateLimitPolicy.AddressLimit; sent++)
            (await SendAsync(editorial, null, sent == 0 ? Inquiry() : null)).Should()
                .Be(sent == 0 ? HttpStatusCode.Accepted : HttpStatusCode.BadRequest, $"enquiry {sent + 1} is read");
    }

    [Fact]
    public async Task Session_ShouldStillSignAMemberIn_WhenTheBearerSchemeIsRegistered()
    {
        using var issuer = new FakeTokenIssuer();
        await using var host = await HostAsync(issuer);
        using var member = await SignedIn(host.Factory, Viewer);
        using var relay = host.Client();
        relay.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer", issuer.IssueServiceToken(InquiryRelay.ClientId, Marketing, InquiryRelay.Scope));

        using var read = await member.GetAsync("/api/marketing/inquiries");
        using var refused = await relay.GetAsync("/api/marketing/inquiries");

        read.StatusCode.Should().Be(HttpStatusCode.OK);
        refused.StatusCode.Should().Be(HttpStatusCode.Unauthorized, "the relay's token opens no private route");
    }

    /// <summary>A host that takes the issuer's service tokens; it reads both addresses while it is built.</summary>
    private static Task<MarketingHost> HostAsync(FakeTokenIssuer issuer) =>
        MarketingHost.CreateAsync(new Dictionary<string, string?>(), configure: builder =>
        {
            builder.UseSetting("Identity:Resource:Uri", Marketing);
            builder.UseSetting("Identity:Client:Authority", "https://identity.example.test/");
            builder.ConfigureTestServices(services => services.AddFakeTokenIssuer(issuer));
        });

    /// <summary>Posts an enquiry, or without one an empty form the service reads and refuses with 400.</summary>
    private static async Task<HttpStatusCode> SendAsync(HttpClient client, string? token, object? inquiry = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, Route)
        {
            Content = JsonContent.Create(inquiry ?? new { submissionId = "" }),
        };
        if (token is not null) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var response = await client.SendAsync(request);
        return response.StatusCode;
    }

    private static object Inquiry() => new
    {
        submissionId = Guid.NewGuid(),
        name = "Reader",
        contactMethod = "email",
        contact = "reader@example.test",
        message = "Is it still available?",
        sourcePath = "/journal/",
        consent = true,
        website = "",
    };
}
