namespace OcharoMarketing.Api.Access;

/// <summary>Names the one service that sends visitors' enquiries on, and what its token must carry.</summary>
public static class InquiryRelay
{
    /// <summary>The scope Identity grants the relay on Marketing's resource.</summary>
    public const string Scope = "marketing.inquiries.relay";

    /// <summary>The relay's Identity client: Editorial, whose public site carries the enquiry form.</summary>
    public const string ClientId = "editorial";

    private const string Item = "Ocharo.InquiryRelay";

    /// <summary>Marks a request the relay's own token vouches for.</summary>
    /// <param name="http">The request.</param>
    public static void Admit(HttpContext http) => http.Items[Item] = true;

    /// <summary>Whether the relay's own token vouched for a request.</summary>
    /// <param name="http">The request.</param>
    public static bool IsAdmitted(HttpContext http) => http.Items.ContainsKey(Item);
}
