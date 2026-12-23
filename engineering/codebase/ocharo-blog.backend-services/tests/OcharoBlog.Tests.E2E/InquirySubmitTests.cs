using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using OcharoBlog.Application.Blog.Commands;
using OcharoBlog.Application.Blog.Models;
using OcharoBlog.Infrastructure.Blog;
using OcharoBlog.Infrastructure.Blog.CommandHandlers;
using OcharoBlog.Infrastructure.Blog.Integrations.Marketing;
using WoD.Sdk.Beta.Be.Mediator.Result;

namespace OcharoBlog.Tests.E2E;

/// <summary>The enquiry's handler over its Marketing client, without a host.</summary>
public sealed class InquirySubmitTests
{
    [Fact]
    public async Task Submit_ShouldKeepTheSubmissionIdentity_WhenTheReceiverTimesOutAfterReceipt()
    {
        var receiver = new ReceiptHandler();
        var handler = Handler(receiver);
        var command = new InquirySubmitCommand
        {
            Enquiry = JsonSerializer.SerializeToElement(new
            {
                submissionId = Guid.NewGuid().ToString(), name = "Synthetic buyer", contactMethod = "email",
                contact = "buyer@example.test", message = "Synthetic availability enquiry.",
                sourcePath = "/catalogue/pieces/abaya/", productId = "abaya-v01", consent = true,
            }),
        };

        var lost = Refusal(await handler.HandleAsync(command, CancellationToken.None));
        var retry = Reply(await handler.HandleAsync(command, CancellationToken.None));

        Refusals.Status(lost).Should().Be(503);
        lost.Message.Should().Contain("may already be saved");
        retry.StatusCode.Should().Be(202);
        retry.Body.Should().Contain("synthetic-reference");
        receiver.Attempts.Count.Should().Be(2);
        receiver.Attempts[1].Should().Be(receiver.Attempts[0]);
        receiver.Stored.Should().ContainSingle();
    }

    [Fact]
    public async Task Submit_ShouldPropagateCancellation_WhenTheCallerCancels()
    {
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();
        var handler = Handler(new ReceiptHandler());
        var command = new InquirySubmitCommand { Enquiry = JsonSerializer.SerializeToElement(new { }) };

        await FluentActions.Awaiting(async () => await handler.HandleAsync(command, cancelled.Token))
            .Should()
            .ThrowAsync<OperationCanceledException>();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("http://localhost:8355")]
    [InlineData("https://user:password@localhost:8354")]
    public async Task Submit_ShouldRefuseWithoutSending_WhenTheReceiverIsMissingOrUnsafe(string? origin)
    {
        var receiver = new ReceiptHandler();
        var command = new InquirySubmitCommand { Enquiry = JsonSerializer.SerializeToElement(new { }) };

        var refusal = Refusal(await Handler(receiver, origin).HandleAsync(command, CancellationToken.None));

        Refusals.Status(refusal).Should().Be(503);
        refusal.Message.Should().Be("Enquiries are unavailable. Use Ocharo's listed contact channels.");
        receiver.Attempts.Should().BeEmpty();
    }

    private static InquirySubmitCommandHandler Handler(
        HttpMessageHandler receiver,
        string? origin = "https://localhost:8354") =>
        new(
            new MarketingInquiryClient(
                new HttpClient(receiver),
                Options.Create(new BlogOptions { MarketingBaseUrl = origin })),
            NullLogger<InquirySubmitCommandHandler>.Instance);

    private static InquiryReply Reply(AppResult<InquiryReply> result) =>
        result.Match<InquiryReply>(ok => ok.Data, fail => throw new InvalidOperationException(fail.Error.Message));

    private static AppError Refusal(AppResult<InquiryReply> result) =>
        result.Match<AppError>(_ => throw new InvalidOperationException("Expected a refusal."), fail => fail.Error);

    /// <summary>Stores the first enquiry and loses its answer, then accepts.</summary>
    private sealed class ReceiptHandler : HttpMessageHandler
    {
        public List<string> Attempts { get; } = [];
        public Dictionary<string, string> Stored { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            var body = await request.Content!.ReadAsStringAsync(ct);
            Attempts.Add(body);
            using var input = JsonDocument.Parse(body);
            Stored.TryAdd(input.RootElement.GetProperty("submissionId").GetString()!, body);
            if (Attempts.Count == 1) throw new TaskCanceledException("Simulated lost response after persistence.");
            return new(HttpStatusCode.Accepted)
            {
                Content = JsonContent.Create(new { reference = "synthetic-reference" }),
            };
        }
    }
}
