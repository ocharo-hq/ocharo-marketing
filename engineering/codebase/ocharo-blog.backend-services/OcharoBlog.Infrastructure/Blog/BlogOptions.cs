using System.Text.RegularExpressions;
using OcharoBlog.Domain.Blog.Constants;

namespace OcharoBlog.Infrastructure.Blog;

/// <summary>Blog host options (section <c>Blog</c>).</summary>
public sealed partial class BlogOptions
{
    public const string Section = "Blog";

    /// <summary>The fewest seconds between scheduled-publishing passes; <c>0</c> turns the passes off.</summary>
    public const int MinimumSchedulerSeconds = 5;

    /// <summary>The Identity organization this Editorial instance belongs to; only its members reach the private
    /// routes. Required.</summary>
    public Guid OrganizationId { get; set; }

    public string? PlatformBaseUrl { get; set; }

    /// <summary>The brand's slug in Platform's public feeds: lowercase letters, digits and single hyphens.</summary>
    public string BrandSlug { get; set; } = "ocharo";

    /// <summary>Explicit HTTPS entry to the catalogue operator app; absent by default and excluded from static
    /// exports.</summary>
    public string? CatalogueAdminUrl { get; set; }

    /// <summary>Runtime data root for blobs; relative paths resolve against the content root.</summary>
    public string DataRoot { get; set; } = "App_Data";

    /// <summary>Seed JSON (topics + stories) imported into an empty blog.</summary>
    public string? SeedFile { get; set; } = "SeedData/journal-seed.json";

    /// <summary>Folder with the approved journal images named in the seed (read-only; hashes recorded).</summary>
    public string? SeedAssetRoot { get; set; }

    /// <summary>Ocharo Catalogue origin for the public feed, e.g. https://localhost:8278.</summary>
    public string? CatalogueBaseUrl { get; set; }

    /// <summary>Ocharo Brand origin; when reachable its logo and links replace the blog's own, e.g.
    /// https://localhost:8286.</summary>
    public string? BrandBaseUrl { get; set; }

    /// <summary>Ocharo Desk's HTTPS origin, which removes backgrounds; unset leaves removal unavailable.</summary>
    public string? DeskBaseUrl { get; set; }

    /// <summary>Ocharo Marketing's HTTPS address, which enquiries go to; unset answers them with 503.</summary>
    public string? MarketingBaseUrl { get; set; }

    /// <summary>Other HTTPS origins, such as <c>https://studio.example.com</c>, whose writes Editorial accepts
    /// besides its own; each is scheme, host and an optional port, with no path.</summary>
    public IList<string> TrustedOrigins { get; set; } = [];

    /// <summary>Seconds between scheduled-publishing passes: <c>0</c> turns them off, else at least
    /// <see cref="MinimumSchedulerSeconds"/>.</summary>
    public int SchedulerSeconds { get; set; } = 30;

    /// <summary>The largest image Editorial stores, in bytes: 1 to <see cref="MediaBounds.MaxBytes"/>.</summary>
    public long MaximumImageBytes { get; set; } = MediaBounds.MaxBytes;

    public int PreviewSize { get; set; } = 1400;

    /// <summary>The origin the catalogue is read from: Platform's, else Catalogue's; none while unset.</summary>
    public string? CatalogueOrigin => Origin(PlatformBaseUrl) ?? Origin(CatalogueBaseUrl);

    /// <summary>The origin the brand kit is read from: Platform's when set, else Brand's; none while unset.</summary>
    public string? BrandOrigin => Origin(PlatformBaseUrl) ?? Origin(BrandBaseUrl);

    /// <summary>Whether Platform's canonical feeds are read instead of the pilot apps' own.</summary>
    public bool ReadsPlatform => Origin(PlatformBaseUrl) is not null;

    /// <summary>Whether <paramref name="value"/> is an HTTPS origin: scheme, host and an optional port.</summary>
    public static bool IsHttpsOrigin(string? value) =>
        Uri.TryCreate(value, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps
        && uri.UserInfo.Length == 0 && uri.GetLeftPart(UriPartial.Authority) == value;

    /// <summary>Whether <paramref name="value"/> is unset or an absolute HTTP(S) address without credentials.</summary>
    public static bool IsAddress(string? value) =>
        string.IsNullOrWhiteSpace(value)
        || Uri.TryCreate(value, UriKind.Absolute, out var uri)
            && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps) && uri.UserInfo.Length == 0;

    /// <summary>Whether a value is unset or an HTTPS address without credentials, query or fragment.</summary>
    public static bool IsHttpsAddress(string? value) =>
        string.IsNullOrWhiteSpace(value)
        || !value.Any(char.IsControl)
            && Uri.TryCreate(value, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps
            && uri.UserInfo.Length == 0 && uri.Query.Length == 0 && uri.Fragment.Length == 0;

    /// <summary>Whether <paramref name="value"/> is lowercase letters and digits joined by single hyphens.</summary>
    public static bool IsSlug(string? value) => value is not null && Slug().IsMatch(value);

    private static string? Origin(string? value)
    {
        return string.IsNullOrWhiteSpace(value) ? null : value.Trim().TrimEnd('/');
    }

    [GeneratedRegex("^[a-z0-9]+(?:-[a-z0-9]+)*$")]
    private static partial Regex Slug();
}
