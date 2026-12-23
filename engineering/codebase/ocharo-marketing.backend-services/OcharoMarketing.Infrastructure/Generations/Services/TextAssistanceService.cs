using OcharoMarketing.Application.Core.Constants;
using OcharoMarketing.Application.Core.Errors;
using OcharoMarketing.Application.Generations.Models;
using OcharoMarketing.Application.Generations.Services;
using OcharoMarketing.Application.Providers;
using OcharoMarketing.Domain.Core.Enums;
using OcharoMarketing.Domain.Core.Extensions;
using WoD.Sdk.Beta.Be.Foundation.Errors;

namespace OcharoMarketing.Infrastructure.Generations.Services;

/// <summary>Provides paid copy suggestions for a person to review.</summary>
public sealed class TextAssistanceService(
    IEnumerable<IContentAssistanceBroker> brokers,
    IExternalMarketingService connections) : ITextAssistanceService
{
    private const string Provider = "openai";

    /// <inheritdoc />
    public async Task<TextAssistanceModel> AssistAsync(
        string prompt,
        string operation,
        LocaleType locale,
        CancellationToken ct)
    {
        if (!connections.CanGenerate(Provider))
            throw new AppException(MarketingErrors.Conflict(
                ConflictReasonConstants.NotConfigured,
                "Text assistance is not enabled and configured."));
        if (string.IsNullOrWhiteSpace(prompt) || prompt.Length > 16000)
            throw new AppException(MarketingErrors.Invalid("Provide a prompt under 16000 characters."));

        var broker = brokers.Single(item => item.Provider == Provider);
        var result = await broker.AssistAsync(new ContentAssistanceRequest(prompt, operation, locale.ToText()), ct);
        if (result.Outcome != BrokerOutcome.Succeeded || result.Text is null)
            throw new AppException(result switch
            {
                { Outcome: BrokerOutcome.Unsupported } => MarketingErrors.Unprocessable(result.Message),
                // The provider was asked, or may have been, so another call could be paid for a second time.
                { Outcome: BrokerOutcome.Ambiguous or BrokerOutcome.Succeeded } or { Code: "no_suggestion" } =>
                    MarketingErrors.OutcomeUnknown(result.Message),
                _ => MarketingErrors.Refused(result.Message),
            });

        return new TextAssistanceModel(result.Text, result.Provider, result.Model);
    }
}
