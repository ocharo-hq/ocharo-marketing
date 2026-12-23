using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;

namespace OcharoBlog.Tests.E2E;

/// <summary>What of a visitor's enquiry reaches Marketing, and what a refusal without a reason tells them.</summary>
public sealed class InquiryTransportTests
{
    private const string Route = "/api/public/inquiries";

    /// <summary>The most bytes Marketing takes.</summary>
    private const int MarketingLimit = 12_000;

    /// <summary>The longest message the form takes, in letters of two bytes each.</summary>
    private static readonly string LongMessage = new('ж', 3000);

    [Fact]
    public async Task Submit_ShouldSendTheBodyAsItCame_WhenTheMessageIsCyrillic()
    {
        var receiver = new Receiver(HttpStatusCode.Accepted);
        await using var host = Host(receiver);
        using var client = host.Client();
        var sent = JsonSerializer.Serialize(
            new { submissionId = Guid.NewGuid(), name = "Нодира", message = LongMessage },
            new JsonSerializerOptions { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping });

        using var response = await client.PostAsync(Route, new StringContent(sent, Encoding.UTF8, "application/json"));

        response.StatusCode.Should().Be(HttpStatusCode.Accepted);
        receiver.ContentType.Should().Be("application/json; charset=utf-8");
        Encoding.UTF8.GetString(receiver.Body).Should().Be(sent);
        receiver.Body.Length.Should().BeLessThan(MarketingLimit);
    }

    [Fact]
    public async Task SubmitForm_ShouldFitMarketingsLimit_WhenTheMessageIsCyrillic()
    {
        var receiver = new Receiver(HttpStatusCode.Accepted);
        await using var host = Host(receiver);
        using var client = host.Client();

        using var response = await client.PostAsync(Route, Form(LongMessage));

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        receiver.Body.Length.Should().BeLessThan(MarketingLimit);
        JsonDocument.Parse(receiver.Body).RootElement.GetProperty("message").GetString().Should().Be(LongMessage);
    }

    [Theory]
    [InlineData(HttpStatusCode.TooManyRequests, "wait a minute")]
    [InlineData(HttpStatusCode.RequestEntityTooLarge, "Shorten the message")]
    [InlineData(HttpStatusCode.BadRequest, "Review the supplied details")]
    public async Task Submit_ShouldSayWhatToDo_WhenMarketingGivesNoReason(HttpStatusCode status, string advice)
    {
        await using var host = Host(new Receiver(status));
        using var client = host.Client();

        using var script = await client.PostAsJsonAsync(Route, new { submissionId = "test" });
        using var form = await client.PostAsync(Route, Form("A question"));

        script.StatusCode.Should().Be(status);
        (await script.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("detail").GetString()
            .Should().Contain(advice);
        form.StatusCode.Should().Be(status);
        (await form.Content.ReadAsStringAsync()).Should().Contain(advice);
    }

    [Theory]
    [InlineData(null, "could not be reached")]
    [InlineData(HttpStatusCode.BadGateway, "with 502")]
    public async Task Submit_ShouldLogAWarningWithoutTheVisitor_WhenMarketingFails(
        HttpStatusCode? status,
        string expected)
    {
        var logs = new CapturedLogs();
        await using var host = Host(new Receiver(status), logs);
        using var client = host.Client();

        using var response = await client.PostAsJsonAsync(
            Route,
            new { submissionId = "test", name = "Nodira", contact = "nodira@example.test", message = "A question" });

        ((int)response.StatusCode).Should().BeInRange(500, 599);
        logs.Warnings.Where(line => line.Contains("Marketing", StringComparison.Ordinal))
            .Should().ContainSingle().Which.Should().Contain(expected);
        logs.Warnings.Should().NotContain(line =>
            line.Contains("Nodira", StringComparison.OrdinalIgnoreCase) || line.Contains("question"));
    }

    [Theory]
    [InlineData(HttpStatusCode.OK, "text/html", "<!doctype html><title>Welcome</title>")]
    [InlineData(HttpStatusCode.OK, "application/json", "{\"status\":\"ok\"}")]
    [InlineData(HttpStatusCode.Accepted, "application/json", "{\"reference\":\" \"}")]
    [InlineData(HttpStatusCode.Accepted, "application/json", "[\"receipt-42\"]")]
    [InlineData(HttpStatusCode.NoContent, "text/plain", "")]
    public async Task Submit_ShouldNotCountAsSaved_WhenTheAnswerIsNotMarketings(
        HttpStatusCode status,
        string mediaType,
        string answer)
    {
        var logs = new CapturedLogs();
        await using var host = Host(new Receiver(status, answer, mediaType), logs);
        using var client = host.Client();
        var id = Guid.NewGuid().ToString();

        using var script = await client.PostAsJsonAsync(
            Route,
            new { submissionId = id, name = "Nodira", contact = "nodira@example.test", message = "A question" });
        using var form = await client.PostAsync(Route, Form("A question", id));
        var page = await form.Content.ReadAsStringAsync();

        script.StatusCode.Should().Be(HttpStatusCode.ServiceUnavailable);
        (await script.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("detail").GetString()
            .Should().Contain("may already be saved");
        form.StatusCode.Should().Be(HttpStatusCode.ServiceUnavailable);
        page.Should().Contain("Your enquiry was not sent").And.Contain("may already be saved").And.Contain(id);
        logs.Warnings.Where(line => line.Contains("Marketing", StringComparison.Ordinal))
            .Should().HaveCount(2)
            .And.OnlyContain(line => line.Contains($"{(int)status}") && line.Contains("no reference"));
        logs.Warnings.Should().NotContain(line =>
            line.Contains("nodira", StringComparison.OrdinalIgnoreCase)
            || line.Contains("Нодира", StringComparison.Ordinal)
            || line.Contains("question", StringComparison.Ordinal));
    }

    private static FormUrlEncodedContent Form(string message, string? id = null) => new(new Dictionary<string, string>
    {
        ["submissionId"] = id ?? Guid.NewGuid().ToString(), ["name"] = "Нодира", ["contactMethod"] = "email",
        ["contact"] = "buyer@example.test", ["message"] = message, ["sourcePath"] = "/catalogue/",
        ["consent"] = "true",
    });

    private static EditorialHost Host(Receiver receiver, CapturedLogs? logs = null) => EditorialHost.Create(
        new Dictionary<string, string?> { ["Blog:MarketingBaseUrl"] = "https://receiver.test" },
        logs,
        services => services.AddHttpClient("ocharo-inquiries").ConfigurePrimaryHttpMessageHandler(() => receiver));

    /// <summary>Keeps the last body it got; answers a status and a text, or cannot be reached.</summary>
    private sealed class Receiver(
        HttpStatusCode? status,
        string answer = "{\"reference\":\"receipt-42\"}",
        string mediaType = "text/plain") : HttpMessageHandler
    {
        public byte[] Body { get; private set; } = [];
        public string? ContentType { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Body = await request.Content!.ReadAsByteArrayAsync(ct);
            ContentType = request.Content.Headers.ContentType?.ToString();
            return status is { } code
                ? new HttpResponseMessage(code) { Content = new StringContent(answer, Encoding.UTF8, mediaType) }
                : throw new HttpRequestException("No connection could be made.");
        }
    }
}
