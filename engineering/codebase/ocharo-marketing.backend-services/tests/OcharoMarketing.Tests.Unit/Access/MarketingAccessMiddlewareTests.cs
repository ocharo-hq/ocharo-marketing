using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.Routing.Patterns;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using AwesomeAssertions;
using OcharoMarketing.Api.Access;
using Xunit;
using static OcharoMarketing.Tests.Support.MarketingTestIdentity;

namespace OcharoMarketing.Tests.Unit.Access;

/// <summary>Covers the permission a write needs by its route, and what the controllers learn of the caller.</summary>
public sealed class MarketingAccessMiddlewareTests
{
    private const string Write = "/API/Marketing/Drafts/abc";

    [Theory]
    [InlineData(MarketingAccess.EditPermission, StatusCodes.Status204NoContent)]
    [InlineData(MarketingAccess.ApprovePermission, StatusCodes.Status403Forbidden)]
    // A write route that declares nothing is held to the stricter permission.
    [InlineData(null, StatusCodes.Status403Forbidden)]
    public async Task Write_ShouldNeedThePermissionItsRouteDeclares(string? permission, int editorStatus)
    {
        foreach (var method in new[] { "POST", "PUT", "PATCH", "DELETE" })
        {
            (await InvokeAsync(Editor, Write, method, permission)).Response.StatusCode.Should().Be(editorStatus);
            (await InvokeAsync(Viewer, Write, method, permission)).Response.StatusCode
                .Should().Be(StatusCodes.Status403Forbidden);
            (await InvokeAsync(Owner, Write, method, permission)).Response.StatusCode
                .Should().Be(StatusCodes.Status204NoContent);
        }
    }

    [Fact]
    public async Task PostThatOnlyReads_ShouldStayOpenToEveryMember_AndClosedToVisitors()
    {
        (await InvokeOnAsync(Viewer, Write, "POST", [new ReadRouteAttribute()])).Response.StatusCode
            .Should().Be(StatusCodes.Status204NoContent);
        (await InvokeOnAsync(null, Write, "POST", [new ReadRouteAttribute()])).Response.StatusCode
            .Should().Be(StatusCodes.Status401Unauthorized);
    }

    [Theory]
    [InlineData("GET")]
    [InlineData("HEAD")]
    [InlineData("OPTIONS")]
    public async Task Read_ShouldStayOpenToEveryMember_WhateverTheRouteDeclares(string method)
    {
        foreach (var permission in new[] { null, MarketingAccess.EditPermission, MarketingAccess.ApprovePermission })
            (await InvokeAsync(Viewer, Write, method, permission)).Response.StatusCode
                .Should().Be(StatusCodes.Status204NoContent);
    }

    [Theory]
    [InlineData("/api/public/inquiries", "POST")]
    [InlineData("/API/PUBLIC/INQUIRIES", "POST")]
    [InlineData("/api/runtime-config", "GET")]
    [InlineData("/api/system/status", "GET")]
    [InlineData("/health", "GET")]
    [InlineData("/health", "PATCH")]
    [InlineData("/api/identity/session", "GET")]
    [InlineData("/API/IDENTITY/SIGN-OUT", "POST")]
    [InlineData("/", "GET")]
    [InlineData("/assets/app.js", "GET")]
    [InlineData("/media/example", "GET")]
    public async Task PublicRoutes_ShouldPassAndCarryNoCaller_WhenNoPersonIsSignedIn(string path, string method)
    {
        var context = await InvokeAsync(null, path, method);

        context.Response.StatusCode.Should().Be(StatusCodes.Status204NoContent);
        (context.Items.ContainsKey("Ocharo.UserId")).Should().BeFalse();
    }

    [Theory]
    [InlineData(nameof(Owner))]
    [InlineData(nameof(Editor))]
    [InlineData(nameof(Viewer))]
    public async Task Members_ShouldReachControllersWithTheirClaims(string name)
    {
        var person = name switch { nameof(Owner) => Owner, nameof(Editor) => Editor, _ => Viewer };

        var context = await InvokeAsync(person, "/api/marketing/workspace", "GET");

        context.Response.StatusCode.Should().Be(StatusCodes.Status204NoContent);
        (context.Items["Ocharo.OrganizationId"]).Should().Be(Organization.ToString("D"));
        (context.Items["Ocharo.UserId"]).Should().Be(person.Subject);
    }

    private static Task<DefaultHttpContext> InvokeAsync(
        Person? person, string path, string method, string? permission = null) => InvokeOnAsync(
            person, path, method, permission is null ? [] : [new WritePermissionAttribute(permission)]);

    /// <summary>Runs the middleware on a route that declares the given metadata.</summary>
    private static async Task<DefaultHttpContext> InvokeOnAsync(
        Person? person, string path, string method, object[] metadata)
    {
        var context = new DefaultHttpContext
        {
            RequestServices = new ServiceCollection().AddLogging().BuildServiceProvider()
        };
        context.Request.Path = path;
        context.Request.Method = method;
        context.Request.Scheme = "https";
        context.Request.Host = new HostString("localhost:8276");
        context.Response.Body = new MemoryStream();
        if (person is not null) context.User = Principal(person);
        context.SetEndpoint(new RouteEndpoint(
            _ => Task.CompletedTask,
            RoutePatternFactory.Parse("/route"),
            order: 0,
            new EndpointMetadataCollection(metadata),
            "route"));
        var middleware = new MarketingAccessMiddleware(next =>
        {
            next.Response.StatusCode = StatusCodes.Status204NoContent;
            return Task.CompletedTask;
        }, Options.Create(new MarketingAccessOptions { OrganizationId = Organization }));
        await middleware.InvokeAsync(context);
        return context;
    }
}
