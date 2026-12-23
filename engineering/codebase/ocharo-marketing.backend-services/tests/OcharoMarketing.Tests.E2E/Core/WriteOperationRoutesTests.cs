using System.Net;
using AwesomeAssertions;
using OcharoMarketing.Application.Providers;
using OcharoMarketing.Tests.E2E.Posts;
using OcharoMarketing.Tests.Support;
using Xunit;
using static OcharoMarketing.Tests.E2E.Core.WriteOperationRig;

namespace OcharoMarketing.Tests.E2E.Core;

/// <summary>Covers every write a client names by an <c>operationId</c>, over its route.</summary>
public sealed class WriteOperationRoutesTests
{
    [Theory]
    [MemberData(nameof(Writes), MemberType = typeof(WriteOperationRig))]
    public async Task Write_ShouldHappenOnce_HoweverOftenItsRequestIsSent(string write)
    {
        var broker = new Suggestions();
        await using var host = await CreateAsync(broker);
        using var client = await host.SignedInAsync(MarketingTestIdentity.Member);
        var target = await PrepareAsync(client);
        var id = Guid.NewGuid().ToString();

        var both = await Task.WhenAll(
            SendAsync(client, write, target, id, "First"), SendAsync(client, write, target, id, "First"));
        var rows = await CountAsync(host);
        var repeat = await PostHost.ReadAsync(await SendAsync(client, write, target, id, "First"));

        foreach (var response in both)
        {
            if (response.StatusCode == HttpStatusCode.Conflict)
                (await PostHost.ReadAsync(response, HttpStatusCode.Conflict)).GetProperty("reason").GetString()
                    .Should().Be("operation_running");
            else
                (await PostHost.ReadAsync(response)).GetRawText().Should().Be(repeat.GetRawText());
        }

        both.Should().Contain(response => response.StatusCode == HttpStatusCode.OK);
        (await CountAsync(host)).Should().Be(rows);
        rows.Should().Be(write switch
        {
            "draft" or "copy" or "drafts" or "story" => "2 drafts, 0 plans, 1 images, 0 jobs",
            "fill" => "1 drafts, 1 plans, 1 images, 0 jobs",
            "asset" => "1 drafts, 0 plans, 2 images, 0 jobs",
            "card" or "image" => "1 drafts, 0 plans, 1 images, 1 jobs",
            _ => "1 drafts, 0 plans, 1 images, 0 jobs",
        });
        broker.Calls.Should().Be(write == "text" ? 1 : 0);
    }

    [Theory]
    [MemberData(nameof(Writes), MemberType = typeof(WriteOperationRig))]
    public async Task Write_ShouldBeRefused_WhenItsIdNamesAnotherOneOrIsMissing(string write)
    {
        var broker = new Suggestions();
        await using var host = await CreateAsync(broker);
        using var client = await host.SignedInAsync(MarketingTestIdentity.Member);
        var target = await PrepareAsync(client);
        var id = Guid.NewGuid().ToString();
        await PostHost.ReadAsync(await SendAsync(client, write, target, id, "First"));
        var rows = await CountAsync(host);

        var other = await PostHost.ReadAsync(
            await SendAsync(client, write, target, id, "Second"), HttpStatusCode.Conflict);
        await PostHost.ReadAsync(
            await SendAsync(client, write, target, null, "Second"), HttpStatusCode.BadRequest);
        await PostHost.ReadAsync(
            await SendAsync(client, write, target, Guid.Empty.ToString(), "Second"), HttpStatusCode.BadRequest);

        other.GetProperty("reason").GetString().Should().Be("operation_reused");
        (await CountAsync(host)).Should().Be(rows);
        broker.Calls.Should().Be(write == "text" ? 1 : 0);
    }

    [Fact]
    public async Task Text_ShouldNotBePaidForAgain_WhenItsOutcomeIsLost()
    {
        var broker = new Suggestions { Outcome = BrokerOutcome.Ambiguous };
        await using var host = await CreateAsync(broker);
        using var client = await host.SignedInAsync(MarketingTestIdentity.Member);
        var id = Guid.NewGuid().ToString();

        var first = await PostHost.ReadAsync(
            await SendAsync(client, "text", "", id, "First"), HttpStatusCode.BadGateway);
        var second = await PostHost.ReadAsync(
            await SendAsync(client, "text", "", id, "First"), HttpStatusCode.Conflict);

        first.GetProperty("reason").GetString().Should().Be("operation_unknown");
        second.GetProperty("reason").GetString().Should().Be("operation_unknown");
        broker.Calls.Should().Be(1);
    }
}
