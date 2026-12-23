using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AwesomeAssertions;
using Xunit;
using static OcharoMarketing.Tests.Support.MarketingTestIdentity;

namespace OcharoMarketing.Tests.E2E.Deliveries;

/// <summary>The route an operator settles an unknown delivery by, on the real host.</summary>
public sealed class PublicationConfirmRouteTests
{
    private const string Confirm = "/api/marketing/schedules/missing/reconcile/confirm";

    [Fact]
    public async Task Confirm_ShouldNeedTheApprovePermission()
    {
        await using var host = await MarketingHost.CreateWithDatabaseAsync();
        using var editor = await SignedIn(host.Factory, Editor);
        using var owner = await SignedIn(host.Factory, Owner);
        var input = new { operationId = "none", outcome = "not-sent" };

        using var refused = await editor.PostAsJsonAsync(Confirm, input);
        using var reached = await owner.PostAsJsonAsync(Confirm, input);

        refused.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await refused.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString()
            .Should().Be("approval_permission_required");
        reached.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Theory]
    [InlineData("{\"operationId\":\"none\"}")]
    [InlineData("{\"operationId\":\"none\",\"outcome\":0}")]
    [InlineData("{\"operationId\":\"none\",\"outcome\":\"perhaps\"}")]
    public async Task Confirm_ShouldReturn400_WhenTheOutcomeIsNotNamed(string body)
    {
        await using var host = await MarketingHost.CreateWithDatabaseAsync();
        using var owner = await SignedIn(host.Factory, Owner);
        using var content = new StringContent(body, System.Text.Encoding.UTF8, "application/json");

        using var response = await owner.PostAsync(Confirm, content);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }
}
