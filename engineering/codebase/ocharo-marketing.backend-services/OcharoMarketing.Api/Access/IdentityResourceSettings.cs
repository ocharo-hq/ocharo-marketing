namespace OcharoMarketing.Api.Access;

/// <summary>Holds the <c>Identity:Resource</c> section: Marketing as a resource other services call.</summary>
public sealed class IdentityResourceSettings
{
    /// <summary>The section name.</summary>
    public const string SectionName = "Identity:Resource";

    /// <summary>Gets the audience of service tokens, Marketing's own HTTPS address; unset, no token counts.</summary>
    public string? Uri { get; init; }

    /// <summary>Reads an absolute HTTPS address in the form Identity writes it; null for any other value.</summary>
    /// <param name="value">The setting.</param>
    public static string? HttpsAddress(string? value) =>
        System.Uri.TryCreate(value, UriKind.Absolute, out var uri) && uri.Scheme == System.Uri.UriSchemeHttps
            ? uri.AbsoluteUri
            : null;
}
