using OcharoMarketing.Application.Generations.Models;
using OcharoMarketing.Domain.Core.Enums;

namespace OcharoMarketing.Application.Generations.Services;

/// <summary>Defines paid copy suggestions.</summary>
public interface ITextAssistanceService
{
    /// <summary>Asks the text provider for one suggestion.</summary>
    /// <param name="prompt">The operator's prompt.</param>
    /// <param name="operation">The assistance asked for.</param>
    /// <param name="locale">The copy's language.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    Task<TextAssistanceModel> AssistAsync(
        string prompt,
        string operation,
        LocaleType locale,
        CancellationToken cancellationToken);
}
