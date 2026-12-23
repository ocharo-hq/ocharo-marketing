using Npgsql;
using OcharoMarketing.Application.Cards;
using OcharoMarketing.Application.Core.Errors;
using WoD.Sdk.Beta.Be.Foundation.Errors;

namespace OcharoMarketing.Api.Core.Errors;

/// <summary>Maps the exceptions Marketing answers as client errors: a refused card and a lost database lock.</summary>
public sealed class MarketingExceptionMappingRule : IExceptionMappingRule
{
    /// <inheritdoc />
    public AppError? TryMap(Exception exception)
    {
        return exception switch
        {
            CardRenderingException refused => MarketingErrors.CardNeedsRevision(refused.Message),
            CardCompositionException refused => MarketingErrors.CompositionInvalid(refused.Message),
            _ when IsContention(exception) => MarketingErrors.WorkspaceBusy(),
            _ => null,
        };
    }

    /// <summary>Whether PostgreSQL gave up on a lock another update held, however deep EF Core wrapped it.</summary>
    private static bool IsContention(Exception? exception)
    {
        while (exception is not null and not PostgresException) exception = exception.InnerException;
        return exception is PostgresException
        {
            SqlState: PostgresErrorCodes.SerializationFailure
                or PostgresErrorCodes.DeadlockDetected
                or PostgresErrorCodes.LockNotAvailable,
        };
    }
}
