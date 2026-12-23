using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AwesomeAssertions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Npgsql;
using OcharoMarketing.Application.Providers;
using OcharoMarketing.Infrastructure.Automation.Services;
using OcharoMarketing.Tests.E2E.Posts;
using OcharoMarketing.Tests.Support;
using Xunit;

namespace OcharoMarketing.Tests.E2E.Core;

/// <summary>Covers every write a client names by an <c>operationId</c>, over its route.</summary>
public sealed class WriteOperationRoutesTests
{
    private const string Root = "/api/marketing";

    /// <summary>The writes, by the name the requests below are built for.</summary>
    public static TheoryData<string> Writes =>
        ["draft", "copy", "drafts", "story", "fill", "asset", "card", "image", "text"];

    [Theory]
    [MemberData(nameof(Writes))]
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
    [MemberData(nameof(Writes))]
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

    private static Task<PostHost> CreateAsync(Suggestions broker) => PostHost.CreateAsync(
        builder => builder.ConfigureServices(services =>
        {
            services.RemoveAll<IContentAssistanceBroker>();
            services.AddSingleton<IContentAssistanceBroker>(broker);
            services.AddHttpClient<BlogStoryService>().ConfigurePrimaryHttpMessageHandler(() => new Feed());
        }),
        ("Providers:OpenAi:Enabled", "true"),
        ("Providers:OpenAi:ApiKey", "test-key"),
        ("Marketing:BlogBaseUrl", "https://blog.test"));

    /// <summary>Saves and approves one post and returns its id.</summary>
    private static async Task<string> PrepareAsync(HttpClient client)
    {
        var draft = await PostHost.SaveAsync(client, "Caption");
        var id = draft.GetProperty("id").GetString()!;
        await PostHost.ReadAsync(
            await client.PostAsJsonAsync($"{Root}/drafts/{id}/approve", new { expectedRevision = 1 }));
        return id;
    }

    /// <summary>Sends one write; <paramref name="input"/> is what tells two requests of it apart.</summary>
    private static async Task<HttpResponseMessage> SendAsync(
        HttpClient client, string write, string draftId, string? operationId, string input)
    {
        string[] channels = ["telegram"];
        var isFirst = input == "First";
        if (write == "asset")
        {
            using var form = new MultipartFormDataContent
            {
                { new ByteArrayContent(CardFixtures.Image(true).Bytes), "file", "spare.png" },
                { new StringContent(input), "provenance" },
            };
            if (operationId is not null) form.Add(new StringContent(operationId), "operationId");
            return await client.PostAsync($"{Root}/assets", form);
        }

        // A copy's input is the post it is made of.
        var (route, body) = write switch
        {
            "draft" => ("drafts", (object)new
            {
                operationId, title = input, productId = "nimcha", presetId = "t02-bone", locale = "en",
                caption = "Caption", channels,
            }),
            "copy" => ($"drafts/{(isFirst ? draftId : "other")}/duplicate", new { operationId }),
            "drafts" => ("automation/drafts", new
            {
                operationId, productIds = new[] { "nimcha" }, locale = "en", presetId = "t02-bone", channels,
                template = input,
            }),
            "story" => ("blog/stories/draft", new
            {
                operationId, link = "https://blog.test/journal/one/", productId = "nimcha", channels,
                locale = isFirst ? "en" : "ru", presetId = "t02-bone",
            }),
            "fill" => ("automation/fill", new { operationId, days = isFirst ? 14 : 15 }),
            "card" => ("cards/render", new
            {
                operationId, productId = "nimcha", presetId = "t02-bone", title = input, locale = "en",
            }),
            "image" => ("generation-jobs", new { operationId, provider = "openai", prompt = input }),
            _ => ("assist/text", new { operationId, prompt = input }),
        };
        return await client.PostAsJsonAsync($"{Root}/{route}", body);
    }

    private static async Task<string> CountAsync(PostHost host)
    {
        await using var connection = new NpgsqlConnection(host.Host.ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(
            """
            SELECT concat_ws(', ', (SELECT count(*) FROM marketing.drafts) || ' drafts',
                (SELECT count(*) FROM marketing.schedules) || ' plans',
                (SELECT count(*) FROM marketing.assets) || ' images',
                (SELECT count(*) FROM marketing.generation_jobs) || ' jobs')
            """, connection);
        return (string)(await command.ExecuteScalarAsync())!;
    }

    private sealed class Suggestions : IContentAssistanceBroker
    {
        private int calls;

        public string Provider => "openai";

        public int Calls => calls;

        public BrokerOutcome Outcome { get; init; } = BrokerOutcome.Succeeded;

        public Task<ContentAssistanceResult> AssistAsync(ContentAssistanceRequest request, CancellationToken ct)
        {
            var text = Outcome == BrokerOutcome.Succeeded ? $"Suggestion {Interlocked.Increment(ref calls)}" : null;
            if (text is null) Interlocked.Increment(ref calls);
            return Task.FromResult(new ContentAssistanceResult(Outcome, Provider, text, "code", "Message."));
        }
    }

    private sealed class Feed : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(
                    "<rss><channel><item><title>Atlas</title><link>/journal/one/</link></item></channel></rss>"),
            });
    }
}
