using OcharoMarketing.Application.Core.Constants;
using WoD.Sdk.Beta.Be.Foundation.Errors;

namespace OcharoMarketing.Application.Core.Errors;

/// <summary>Holds Marketing's error catalogue: each kind keeps its code, and carries its status and title.</summary>
public static class MarketingErrors
{
    /// <summary>The metadata key that marks a validation failure answered 422 Unprocessable Content.</summary>
    public const string UnprocessableKey = "unprocessable";

    /// <summary>The metadata key that marks an upstream service that did not answer: the host answers 503.</summary>
    public const string UnavailableKey = "upstreamUnavailable";

    /// <summary>The metadata key that marks an upstream service that refused the call: the host answers 502.</summary>
    public const string RefusedKey = "upstreamRefused";

    /// <summary>The metadata key that marks a paid call whose outcome is lost: the host answers 502.</summary>
    public const string UnknownKey = "outcomeUnknown";

    /// <summary>The metadata key of the reason a refused command names; the answer carries it.</summary>
    public const string ReasonKey = "reason";

    /// <summary>The metadata key of the time a moved plan stands at now; the answer carries it.</summary>
    public const string ScheduledAtKey = "scheduledAt";

    /// <summary>The metadata key of the problem title an error answers with.</summary>
    public const string TitleKey = "problemTitle";

    /// <summary>The title of a command Marketing refused.</summary>
    public const string RejectedTitle = "Marketing command rejected";

    /// <summary>The detail a write that lost a lock to another update answers with.</summary>
    public const string WorkspaceBusyMessage = "Another update is finishing. Reload and retry.";

    /// <summary>Creates the error for input the command cannot accept.</summary>
    /// <param name="message">The safe explanation the client shows.</param>
    public static AppError Invalid(string message)
    {
        return Of(AppErrorType.Validation, message, RejectedTitle);
    }

    /// <summary>Creates the error for a record the command names that does not exist.</summary>
    /// <param name="message">The safe explanation the client shows.</param>
    public static AppError NotFound(string message)
    {
        return Of(AppErrorType.NotFound, message, RejectedTitle);
    }

    /// <summary>Creates the error for a command the current state refuses, such as a stale revision.</summary>
    /// <param name="reason">One of <see cref="ConflictReasonConstants"/>, which the client acts on.</param>
    /// <param name="message">The safe explanation the client shows.</param>
    public static AppError Conflict(string reason, string message)
    {
        return Of(AppErrorType.Conflict, message, RejectedTitle, (ReasonKey, reason));
    }

    /// <summary>Creates the error for a plan somebody moved since the client read it.</summary>
    /// <param name="scheduledAt">When the plan is due now.</param>
    public static AppError ScheduleChanged(DateTimeOffset scheduledAt)
    {
        return Of(
            AppErrorType.Conflict,
            "The plan was moved meanwhile. Check its new time, then try again.",
            RejectedTitle,
            (ReasonKey, ConflictReasonConstants.ScheduleChanged),
            (ScheduledAtKey, scheduledAt));
    }

    /// <summary>Creates the error for an upload outside the accepted size.</summary>
    /// <param name="message">The safe explanation the client shows.</param>
    public static AppError TooLarge(string message)
    {
        return Of(AppErrorType.PayloadTooLarge, message, RejectedTitle);
    }

    /// <summary>Creates the error for an upload of a media type Marketing does not store.</summary>
    /// <param name="message">The safe explanation the client shows.</param>
    public static AppError UnsupportedMedia(string message)
    {
        return Of(AppErrorType.UnsupportedMediaType, message, RejectedTitle);
    }

    /// <summary>Creates the error for a command that needs the operator's identity and has none.</summary>
    /// <param name="message">The safe explanation the client shows.</param>
    public static AppError Unauthenticated(string message)
    {
        return Of(AppErrorType.Unauthorized, message, RejectedTitle);
    }

    /// <summary>Creates the error for a command over its budget.</summary>
    /// <param name="message">The safe explanation the client shows.</param>
    public static AppError Throttled(string message)
    {
        return Of(AppErrorType.TooManyRequests, message, RejectedTitle);
    }

    /// <summary>Creates the error for an upstream service that did not answer.</summary>
    /// <param name="message">The safe explanation the client shows.</param>
    public static AppError Unavailable(string message)
    {
        return Of(AppErrorType.Unexpected, message, RejectedTitle, (UnavailableKey, true));
    }

    /// <summary>Creates the error for an upstream service that refused the call.</summary>
    /// <param name="message">The safe explanation the client shows.</param>
    public static AppError Refused(string message)
    {
        return Of(AppErrorType.Unexpected, message, RejectedTitle, (RefusedKey, true));
    }

    /// <summary>Creates the error for a paid call that was made, or may have been, and left no answer.</summary>
    /// <param name="message">The safe explanation the client shows.</param>
    public static AppError OutcomeUnknown(string message)
    {
        return Of(
            AppErrorType.Unexpected,
            message,
            RejectedTitle,
            (RefusedKey, true),
            (UnknownKey, true),
            (ReasonKey, ConflictReasonConstants.OperationUnknown));
    }

    /// <summary>Creates the error for a well-formed request Marketing cannot carry out.</summary>
    /// <param name="message">The safe explanation the client shows.</param>
    public static AppError Unprocessable(string message)
    {
        return Of(AppErrorType.Validation, message, RejectedTitle, (UnprocessableKey, true));
    }

    /// <summary>Creates the error for a card the renderer refused, marked by <see cref="UnprocessableKey"/>.</summary>
    /// <param name="message">The renderer's guidance.</param>
    public static AppError CardNeedsRevision(string message)
    {
        return Of(AppErrorType.Validation, message, "Card needs revision", (UnprocessableKey, true));
    }

    /// <summary>Creates the error for a composition the card renderer cannot draw.</summary>
    /// <param name="message">The composer's guidance.</param>
    public static AppError CompositionInvalid(string message)
    {
        return Of(AppErrorType.Validation, message, "Invalid composition");
    }

    /// <summary>Creates the error for a write that lost a lock to another update.</summary>
    public static AppError WorkspaceBusy()
    {
        return Of(
            AppErrorType.Conflict,
            WorkspaceBusyMessage,
            "Workspace busy",
            (ReasonKey, ConflictReasonConstants.WorkspaceBusy));
    }

    /// <summary>Tells whether an error is an upstream failure: a service that did not answer or refused.</summary>
    /// <param name="error">The error to inspect.</param>
    public static bool IsUpstreamFailure(AppError error)
    {
        ArgumentNullException.ThrowIfNull(error);
        return IsMarked(error, UnavailableKey) || IsMarked(error, RefusedKey);
    }

    /// <summary>Tells whether an error carries a marker.</summary>
    /// <param name="error">The error to inspect.</param>
    /// <param name="key">The marker's metadata key.</param>
    public static bool IsMarked(AppError error, string key)
    {
        ArgumentNullException.ThrowIfNull(error);
        return error.Metadata?.ContainsKey(key) == true;
    }

    private static AppError Of(
        AppErrorType type,
        string message,
        string title,
        params ReadOnlySpan<(string Key, object Value)> details)
    {
        var metadata = new Dictionary<string, object?>(StringComparer.Ordinal) { [TitleKey] = title };
        foreach (var (key, value) in details) metadata[key] = value;
        return AppError.Of(type, message, metadata);
    }
}
