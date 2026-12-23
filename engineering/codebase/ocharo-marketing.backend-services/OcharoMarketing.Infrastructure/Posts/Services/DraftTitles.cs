using OcharoMarketing.Application.Posts.Constants;

namespace OcharoMarketing.Infrastructure.Posts.Services;

/// <summary>Builds the titles Marketing gives a draft itself.</summary>
internal static class DraftTitles
{
    /// <summary>Cuts a title to the longest one allowed, never through a character.</summary>
    /// <param name="title">The title.</param>
    public static string Cut(string title)
    {
        if (title.Length <= DraftConstants.MaximumTitleLength) return title;
        var length = DraftConstants.MaximumTitleLength;
        if (char.IsHighSurrogate(title[length - 1])) length--;
        return title[..length].TrimEnd();
    }
}
