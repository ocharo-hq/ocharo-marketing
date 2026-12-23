using Npgsql;
using OcharoBlog.Application.Blog.Errors;
using WoD.Sdk.Beta.Be.Foundation.Errors;

namespace OcharoBlog.Persistence.Blog.Errors;

/// <summary>Maps a constraint another save made this one break to what the editor reads.</summary>
internal static class BlogConstraintErrors
{
    /// <summary>Maps a failed save to its refusal; none when it failed for a reason of its own.</summary>
    /// <param name="exception">The exception the save raised.</param>
    public static AppError? TryMap(Exception exception)
    {
        return ConstraintOf(exception) switch
        {
            "ux_articles_slug" => BlogErrors.Conflict("Another story took that address meanwhile. Reload and retry."),
            "ux_articles_translation_key_language" =>
                BlogErrors.Conflict("An edition in that language already exists."),
            "fk_articles_live_topic" =>
                BlogErrors.Conflict("The story's topic was deleted meanwhile. Choose another topic."),
            _ => BlogSaveRaceExceptionRule.IsLostRace(exception) ? BlogErrors.SaveRaced() : null,
        };
    }

    /// <summary>Returns the name of the constraint a write broke; none for any other failure.</summary>
    /// <param name="exception">The exception the write raised.</param>
    public static string? ConstraintOf(Exception exception)
    {
        var refused = exception as PostgresException ?? exception.InnerException as PostgresException;
        return refused?.ConstraintName;
    }
}
