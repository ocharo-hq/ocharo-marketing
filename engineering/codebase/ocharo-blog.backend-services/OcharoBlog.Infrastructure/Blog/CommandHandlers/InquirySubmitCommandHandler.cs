using Microsoft.Extensions.Logging;
using OcharoBlog.Application.Blog.Commands;
using OcharoBlog.Application.Blog.Errors;
using OcharoBlog.Application.Blog.Models;
using OcharoBlog.Infrastructure.Blog.Integrations.Marketing;
using WoD.Sdk.Beta.Be.Mediator.Cqrs;
using WoD.Sdk.Beta.Be.Mediator.Result;

namespace OcharoBlog.Infrastructure.Blog.CommandHandlers;

/// <summary>Handles <see cref="InquirySubmitCommand"/>.</summary>
internal sealed partial class InquirySubmitCommandHandler(
    MarketingInquiryClient marketing,
    ILogger<InquirySubmitCommandHandler> logger)
    : ICommandHandler<InquirySubmitCommand, AppResult<InquiryReply>>
{
    private const string NotConfigured = "Enquiries are unavailable. Use Ocharo's listed contact channels.";

    private const string Unconfirmed =
        "We could not confirm delivery. Your enquiry may already be saved. Keep your details unchanged and retry to "
        + "recover the same reference.";

    /// <inheritdoc />
    public async ValueTask<AppResult<InquiryReply>> HandleAsync(InquirySubmitCommand request, CancellationToken ct)
    {
        if (!marketing.IsConfigured)
            return AppResult<InquiryReply>.Fail(BlogErrors.Unavailable(NotConfigured));
        try
        {
            var reply = await marketing.SubmitAsync(request.Enquiry, ct);
            if (reply is { IsSuccess: true, IsAccepted: false })
            {
                LogUnreferenced(reply.StatusCode);
                return AppResult<InquiryReply>.Fail(BlogErrors.Unavailable(Unconfirmed));
            }

            if (!reply.IsAccepted && reply.StatusCode is < 400 or >= 500) LogRefused(reply.StatusCode);
            return AppResult<InquiryReply>.Ok(reply);
        }
        catch (Exception e) when (!ct.IsCancellationRequested
            && e is HttpRequestException or IOException or OperationCanceledException)
        {
            LogUnconfirmed(e);
            return AppResult<InquiryReply>.Fail(BlogErrors.Unavailable(Unconfirmed));
        }
    }

    // No line carries the enquiry or the answer: they name a person and how to reach them.
    [LoggerMessage(EventId = 2501, Level = LogLevel.Warning,
        Message = "Marketing could not be reached; a visitor's enquiry was not confirmed.")]
    private partial void LogUnconfirmed(Exception exception);

    [LoggerMessage(EventId = 2502, Level = LogLevel.Warning,
        Message = "Marketing answered a visitor's enquiry with {StatusCode}.")]
    private partial void LogRefused(int statusCode);

    [LoggerMessage(EventId = 2504, Level = LogLevel.Warning,
        Message = "Marketing's address answered a visitor's enquiry with {StatusCode} and no reference; it counts as "
            + "not saved.")]
    private partial void LogUnreferenced(int statusCode);
}
