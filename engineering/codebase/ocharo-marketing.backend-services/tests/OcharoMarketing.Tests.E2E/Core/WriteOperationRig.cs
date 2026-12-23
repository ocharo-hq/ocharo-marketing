using System.Net;
using System.Net.Http.Json;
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

/// <summary>Sends every write a client names by an <c>operationId</c>, over its route.</summary>
internal static class WriteOperationRig
{
    private const string Root = "/api/marketing";

    /// <summary>Gets the writes, by the name the requests below are built for.</summary>
    public static TheoryData<string> Writes =>
        ["draft", "copy", "drafts", "story", "fill", "asset", "card", "image", "text"];

    /// <summary>Creates a host whose paid suggestions and Blog feed are scripted.</summary>
    public static Task<PostHost> CreateAsync(Suggestions broker) => PostHost.CreateAsync(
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
    public static async Task<string> PrepareAsync(HttpClient client)
    {
        var draft = await PostHost.SaveAsync(client, "Caption");
        var id = draft.GetProperty("id").GetString()!;
        await PostHost.ReadAsync(
            await client.PostAsJsonAsync($"{Root}/drafts/{id}/approve", new { expectedRevision = 1 }));
        return id;
    }

    /// <summary>Sends one write; <paramref name="input"/> is what tells two requests of it apart.</summary>
    public static async Task<HttpResponseMessage> SendAsync(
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

    /// <summary>Counts what the writes can make.</summary>
    public static Task<string> CountAsync(PostHost host) => TextAsync(host,
        """
        SELECT concat_ws(', ', (SELECT count(*) FROM marketing.drafts) || ' drafts',
            (SELECT count(*) FROM marketing.schedules) || ' plans',
            (SELECT count(*) FROM marketing.assets) || ' images',
            (SELECT count(*) FROM marketing.generation_jobs) || ' jobs')
        """);

    /// <summary>Reads one text from the host's database.</summary>
    public static async Task<string> TextAsync(PostHost host, string sql)
    {
        await using var connection = new NpgsqlConnection(host.Host.ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        return (string)(await command.ExecuteScalarAsync())!;
    }

    /// <summary>Suggests a numbered text for every call, and counts them.</summary>
    public sealed class Suggestions : IContentAssistanceBroker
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
