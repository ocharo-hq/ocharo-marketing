namespace OcharoMarketing.Infrastructure.Providers.Parsers;

/// <summary>Parses a post's address or id, as Telegram and X write them, into the post it names.</summary>
internal static class PostReferenceParser
{
    /// <summary>The prefix a Telegram channel's id carries and its private post address leaves out.</summary>
    private const string TelegramChannelPrefix = "-100";

    /// <summary>Finds the post a text names; false for anything but one post of that provider and channel.</summary>
    /// <param name="provider">The provider's key.</param>
    /// <param name="destinationId">The channel the post must be in.</param>
    /// <param name="usernames">The channel's public names; without one no public address is taken.</param>
    /// <param name="text">The post's address or id.</param>
    /// <param name="post">The post; an empty one when the text names none.</param>
    internal static bool TryParse(
        string provider,
        string destinationId,
        IReadOnlyCollection<string> usernames,
        string? text,
        out PostReference post)
    {
        var value = text?.Trim() ?? "";
        var url = Uri.TryCreate(value, UriKind.Absolute, out var address) && address.Scheme == Uri.UriSchemeHttps
            ? address
            : null;
        var id = url is null ? value : IdOf(provider, destinationId, usernames, url);
        post = new(id ?? "", url?.GetLeftPart(UriPartial.Path));

        return provider switch
        {
            "telegram" => ProviderInput.IsTelegramAccountId(id),
            "x" => ProviderInput.IsNumericId(id),
            _ => false,
        };
    }

    private static string? IdOf(
        string provider,
        string destinationId,
        IReadOnlyCollection<string> usernames,
        Uri url)
    {
        var path = url.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries);
        bool IsOwn(string name) => usernames.Contains(name, StringComparer.OrdinalIgnoreCase);
        return (provider, url.Host) switch
        {
            // t.me/c/{channel}/{post} names a private channel by its id, t.me/{username}/{post} a public one.
            ("telegram", "t.me" or "telegram.me") => path switch
            {
                ["c", var channel, var id] => TelegramChannelPrefix + channel == destinationId ? id : null,
                ["s", var name, var id] => IsOwn(name) ? id : null,
                [var name, var id] => IsOwn(name) ? id : null,
                _ => null,
            },
            // x.com/i/status/{post} names no account, as the id alone.
            ("x", "x.com" or "www.x.com" or "twitter.com" or "www.twitter.com" or "mobile.twitter.com") => path switch
            {
                [var name, "status", var id, ..] => name == "i" || IsOwn(name) ? id : null,
                ["i", "web", "status", var id] => id,
                _ => null,
            },
            _ => null,
        };
    }
}
