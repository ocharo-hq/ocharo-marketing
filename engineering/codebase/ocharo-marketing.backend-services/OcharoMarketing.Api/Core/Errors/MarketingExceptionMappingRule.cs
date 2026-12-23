using Npgsql;
using OcharoMarketing.Application.Cards;
using OcharoMarketing.Application.Core;
using OcharoMarketing.Application.Core.Errors;
using WoD.Sdk.Beta.Be.Foundation.Errors;

namespace OcharoMarketing.Api.Core.Errors;

/// <summary>Maps the exceptions Marketing answers as client errors: a refused card or text, and a lost lock.</summary>
public sealed class MarketingExceptionMappingRule : IExceptionMappingRule
{
    /// <inheritdoc />
    public AppError? TryMap(Exception exception)
    {
        return exception switch
        {
            CardRenderingException refused => MarketingErrors.CardNeedsRevision(refused.Message),
            CardCompositionException refused => MarketingErrors.CompositionInvalid(refused.Message),
            _ => FindSqlState(exception) switch
            {
                // PostgreSQL gave up on a lock another update held.
                PostgresErrorCodes.SerializationFailure
                    or PostgresErrorCodes.DeadlockDetected
                    or PostgresErrorCodes.LockNotAvailable => MarketingErrors.WorkspaceBusy(),
                PostgresErrorCodes.CharacterNotInRepertoire or PostgresErrorCodes.UntranslatableCharacter =>
                    MarketingErrors.Invalid(StorableText.Refusal),
                _ => null,
            },
        };
    }

    /// <summary>Finds the code PostgreSQL refused with, however deep EF Core wrapped it.</summary>
    private static string? FindSqlState(Exception? exception)
    {
        while (exception is not null and not PostgresException) exception = exception.InnerException;
        return (exception as PostgresException)?.SqlState;
    }
}
