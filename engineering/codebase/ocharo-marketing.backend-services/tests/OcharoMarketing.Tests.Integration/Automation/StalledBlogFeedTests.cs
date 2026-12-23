using System.Net;
using AwesomeAssertions;
using Microsoft.Extensions.Options;
using OcharoMarketing.Infrastructure.Automation.Services;
using OcharoMarketing.Infrastructure.Core;
using OcharoMarketing.Tests.Support;
using OcharoMarketing.Tests.Support.Providers;
using WoD.Sdk.Beta.Be.Foundation.Errors;
using Xunit;

namespace OcharoMarketing.Tests.Integration.Automation;

/// <summary>A Blog feed that stops halfway ends within the client's timeout, with its database connection.</summary>
public sealed class StalledBlogFeedTests : IAsyncLifetime
{
    private AutomationHarness harness = null!;

    public async Task InitializeAsync() => harness = await AutomationHarness.CreateAsync();
    public async Task DisposeAsync() => await harness.DisposeAsync();

    [Fact]
    public async Task List_ShouldEndWithinItsTimeout_WhenTheFeedStallsHalfway()
    {
        await using var pass = harness.NewPass();
        using var http = new HttpClient(new ScriptedProviderHandler(
            _ => ScriptedProviderHandler.Stalled(HttpStatusCode.OK, "<rss><channel>"u8.ToArray())))
        {
            Timeout = TimeSpan.FromMilliseconds(500),
        };
        var blog = new BlogStoryService(
            pass.Stores.Automation,
            pass.Stores.Products,
            pass.Marketing,
            http,
            Options.Create(new MarketingOptions { BlogBaseUrl = "http://blog.test" }));

        var refused = await FluentActions
            .Awaiting(() => blog.ListAsync(default).WaitAsync(TimeSpan.FromSeconds(15)))
            .Should().ThrowExactlyAsync<AppException>();

        refused.Which.Message.Should().Contain("Ocharo Blog could not be read");
        ErrorStatus.Of(refused.Which).Should().Be(502);
    }
}
