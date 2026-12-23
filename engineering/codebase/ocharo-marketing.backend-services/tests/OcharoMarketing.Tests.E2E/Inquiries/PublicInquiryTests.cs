using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AwesomeAssertions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Xunit;
using static OcharoMarketing.Tests.Support.MarketingTestIdentity;

namespace OcharoMarketing.Tests.E2E.Inquiries;

/// <summary>The public enquiry form against a running catalogue, on a deployment's settings.</summary>
/// <remarks>The keys are the <c>marketing</c> service's in <c>engineering/deployment/deploy.yml</c>.</remarks>
public sealed class PublicInquiryTests : IAsyncLifetime
{
    private const string PublicRoute = "/api/public/inquiries";
    private const string OperatorRoute = "/api/marketing/inquiries";

    private readonly WebApplication _catalogue = CreateCatalogue();
    private bool _isCatalogueDown;

    public async Task InitializeAsync()
    {
        _catalogue.MapGet("/api/public/catalogue", () => _isCatalogueDown
            ? Results.StatusCode(StatusCodes.Status503ServiceUnavailable)
            : Results.Json(new { brand = "OCHARO", currency = "UZS", products = new[] { new { id = "nimcha-v01" } } }));
        await _catalogue.StartAsync();
    }

    public async Task DisposeAsync() => await _catalogue.DisposeAsync();

    [Fact]
    public async Task Submit_ShouldAccept_WhenThePieceIsPublished()
    {
        await using var host = await DeployedHostAsync();
        using var visitor = host.Client();

        using var response = await visitor.PostAsJsonAsync(PublicRoute, Inquiry("nimcha-v01"));

        response.StatusCode.Should().Be(HttpStatusCode.Accepted);
        var saved = await OnlyInquiryAsync(host);
        saved.GetProperty("productId").GetString().Should().Be("nimcha-v01");
        saved.GetProperty("isProductUnverified").GetBoolean().Should().BeFalse();
    }

    [Fact]
    public async Task Submit_ShouldAcceptAndTellTheOperator_WhenTheCatalogueIsDown()
    {
        _isCatalogueDown = true;
        await using var host = await DeployedHostAsync();
        using var visitor = host.Client();

        using var response = await visitor.PostAsJsonAsync(PublicRoute, Inquiry("nimcha-v01"));

        response.StatusCode.Should().Be(HttpStatusCode.Accepted);
        (await OnlyInquiryAsync(host)).GetProperty("isProductUnverified").GetBoolean().Should().BeTrue();
    }

    [Fact]
    public async Task Submit_ShouldReturn409_WhenThePieceIsNotPublished()
    {
        await using var host = await DeployedHostAsync();
        using var visitor = host.Client();

        using var response = await visitor.PostAsJsonAsync(PublicRoute, Inquiry("withdrawn-v01"));

        response.StatusCode.Should().Be(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Submit_ShouldAnswerTheFirstReference_WhenTheVisitorSendsAgainAfterTheCatalogueReturns()
    {
        _isCatalogueDown = true;
        await using var host = await DeployedHostAsync();
        using var visitor = host.Client();
        var inquiry = Inquiry("nimcha-v01");

        using var first = await visitor.PostAsJsonAsync(PublicRoute, inquiry);
        _isCatalogueDown = false;
        using var second = await visitor.PostAsJsonAsync(PublicRoute, inquiry);

        second.StatusCode.Should().Be(HttpStatusCode.Accepted);
        var repeated = await second.Content.ReadFromJsonAsync<JsonElement>();
        repeated.GetProperty("reused").GetBoolean().Should().BeTrue();
        repeated.GetProperty("reference").GetString().Should()
            .Be((await first.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("reference").GetString());
        await OnlyInquiryAsync(host);
    }

    private static WebApplication CreateCatalogue()
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        return builder.Build();
    }

    /// <summary>A host given the catalogue and Blog addresses under the deployment's names, and no other.</summary>
    private Task<MarketingHost> DeployedHostAsync() => MarketingHost.CreateAsync(new Dictionary<string, string?>
    {
        ["Marketing:CatalogueBaseUrl"] = _catalogue.Urls.Single(),
        ["Marketing:BlogBaseUrl"] = "https://blog.example.test",
    });

    private static object Inquiry(string productId) => new
    {
        submissionId = Guid.NewGuid(),
        name = "Reader",
        contactMethod = "email",
        contact = "reader@example.test",
        message = "Is it still available?",
        sourcePath = $"/catalogue/{productId}/",
        productId,
        consent = true,
        website = "",
    };

    private static async Task<JsonElement> OnlyInquiryAsync(MarketingHost host)
    {
        using var member = await SignedIn(host.Factory, Viewer);
        var page = await member.GetFromJsonAsync<JsonElement>(OperatorRoute);
        page.GetProperty("total").GetInt32().Should().Be(1);
        return page.GetProperty("items").EnumerateArray().Should().ContainSingle().Which;
    }
}
