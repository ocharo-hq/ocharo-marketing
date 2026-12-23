using System.Net;
using AwesomeAssertions;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using OcharoMarketing.Api.Access;
using OcharoMarketing.Tests.E2E.Posts;
using Xunit;
using static OcharoMarketing.Tests.Support.MarketingTestIdentity;

namespace OcharoMarketing.Tests.E2E.Access;

/// <summary>Every private write route declares the permission it needs, approval on exactly these.</summary>
public sealed class WritePermissionTests
{
    private static readonly string[] ApprovalRoutes =
    [
        "POST api/marketing/automation/fill",
        "POST api/marketing/connections/{id}/verify",
        "POST api/marketing/drafts/{id}/approve",
        "POST api/marketing/drafts/{id}/schedule",
        "POST api/marketing/schedules/{id}/cancel",
        "POST api/marketing/schedules/{id}/move",
        "POST api/marketing/schedules/{id}/queue",
        "POST api/marketing/schedules/{id}/reconcile",
        "POST api/marketing/schedules/{id}/reconcile/confirm",
        "PUT api/marketing/automation",
    ];

    [Fact]
    public async Task PrivateWriteRoutes_ShouldEachDeclareTheirPermission()
    {
        await using var host = await MarketingHost.CreateAsync(new Dictionary<string, string?>());

        var writes = Writes(host).ToArray();

        writes.Should().HaveCountGreaterThan(ApprovalRoutes.Length);
        writes.Where(write => write.Permission is null).Select(write => write.Route).Should().BeEmpty();
        writes.Where(write => write.Permission == MarketingAccess.ApprovePermission).Select(write => write.Route)
            .Should().BeEquivalentTo(ApprovalRoutes);
        writes.Select(write => write.Route).Should().NotContain("POST api/marketing/inquiries/search", "it only reads");
    }

    [Fact]
    public async Task ApprovalRoutes_ShouldReturn403_WhenAnEditorCallsThem()
    {
        await using var host = await MarketingHost.CreateAsync(new Dictionary<string, string?>());
        using var editor = await SignedIn(host.Factory, Editor);

        foreach (var route in ApprovalRoutes)
        {
            var parts = route.Split(' ');
            using var request = new HttpRequestMessage(
                new HttpMethod(parts[0]), "/" + parts[1].Replace("{id}", "missing", StringComparison.Ordinal));

            var refused = await PostHost.ReadAsync(await editor.SendAsync(request), HttpStatusCode.Forbidden);

            refused.GetProperty("code").GetString().Should().Be("approval_permission_required", route);
        }
    }

    [Fact]
    public async Task Editor_ShouldArchiveRestoreAndDeletePostsAndImages()
    {
        await using var host = await PostHost.CreateAsync();
        using var editor = await host.SignedInAsync(Editor);
        var draft = await PostHost.SaveAsync(editor, "Caption");
        var post = "/api/marketing/drafts/" + draft.GetProperty("id").GetString();
        const string image = "/api/marketing/assets/front";

        await PostHost.ReadAsync(await editor.PostAsync(post + "/archive", null));
        await PostHost.ReadAsync(await editor.PostAsync(post + "/restore", null));
        using var deleted = await editor.DeleteAsync(post);
        // The seeded product uses the image, which refuses the editor's archive for that reason alone.
        await PostHost.ReadAsync(await editor.PostAsync(image + "/archive", null), HttpStatusCode.Conflict);
        await PostHost.ReadAsync(await editor.PostAsync(image + "/restore", null));

        deleted.StatusCode.Should().Be(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task ArchiveAndDelete_ShouldReturn409_WhileALivePlanUsesThePost()
    {
        await using var host = await PostHost.CreateAsync();
        using var owner = await host.SignedInAsync(Owner);
        var draft = await PostHost.SaveAsync(owner, "Caption");
        await PostHost.PlanAsync(owner, draft);
        var post = "/api/marketing/drafts/" + draft.GetProperty("id").GetString();

        await PostHost.ReadAsync(await owner.PostAsync(post + "/archive", null), HttpStatusCode.Conflict);
        await PostHost.ReadAsync(await owner.DeleteAsync(post), HttpStatusCode.Conflict);
    }

    /// <summary>Lists the private routes that may change state, with the permission each declares.</summary>
    private static IEnumerable<(string Route, string? Permission)> Writes(MarketingHost host) =>
        from endpoint in host.Factory.Services.GetRequiredService<EndpointDataSource>().Endpoints
            .OfType<RouteEndpoint>()
        let route = endpoint.RoutePattern.RawText?.TrimStart('/') ?? ""
        where route.StartsWith("api/", StringComparison.OrdinalIgnoreCase)
            && !route.StartsWith("api/public/", StringComparison.OrdinalIgnoreCase)
            && !route.StartsWith("api/identity/", StringComparison.OrdinalIgnoreCase)
        from method in endpoint.Metadata.GetMetadata<HttpMethodMetadata>()?.HttpMethods ?? []
        where MarketingAccess.IsWrite(method, endpoint)
        select ($"{method} {route}", endpoint.Metadata.GetMetadata<WritePermissionAttribute>()?.Permission);
}
