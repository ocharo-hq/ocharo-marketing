using System.Net;
using System.Net.Http.Json;
using AwesomeAssertions;
using OcharoMarketing.Tests.E2E.Posts;
using OcharoMarketing.Tests.Support;
using Xunit;
using static OcharoMarketing.Tests.Support.MarketingTestIdentity;

namespace OcharoMarketing.Tests.E2E.Access;

/// <summary>A write no route takes answers an editor what it answers the owner, never a missing approval.</summary>
public sealed class UnmatchedRouteTests
{
    [Fact]
    public async Task Write_ShouldAnswerNotFound_WhenNoRouteTakesIt()
    {
        await using var host = await MarketingHost.CreateWithDatabaseAsync();
        using var editor = await SignedIn(host.Factory, Editor);
        using var owner = await SignedIn(host.Factory, Owner);

        foreach (var client in new[] { editor, owner })
        {
            using var unknown = await client.PostAsJsonAsync("/api/marketing/nowhere", new { });
            using var wrongType = await client.PostAsJsonAsync("/api/marketing/assets", new { });
            using var wrongMethod = await client.PutAsJsonAsync("/api/marketing/workspace", new { });

            new[] { unknown.StatusCode, wrongType.StatusCode, wrongMethod.StatusCode }
                .Should().AllBeEquivalentTo(HttpStatusCode.NotFound);
        }
    }

    [Fact]
    public async Task Write_ShouldStillNeedApproval_WhenItsRouteDoes()
    {
        await using var host = await MarketingHost.CreateWithDatabaseAsync();
        using var editor = await SignedIn(host.Factory, Editor);

        var refused = await PostHost.ReadAsync(
            await editor.PostAsync("/api/marketing/automation/fill", null), HttpStatusCode.Forbidden);

        refused.GetProperty("code").GetString().Should().Be("approval_permission_required");
    }

    [Fact]
    public async Task Write_ShouldNeedEditing_WhenAViewerSendsItNowhere()
    {
        await using var host = await MarketingHost.CreateWithDatabaseAsync();
        using var viewer = await SignedIn(host.Factory, Viewer);

        var refused = await PostHost.ReadAsync(
            await viewer.PostAsJsonAsync("/api/marketing/nowhere", new { }), HttpStatusCode.Forbidden);

        refused.GetProperty("code").GetString().Should().Be("edit_permission_required");
    }
}
