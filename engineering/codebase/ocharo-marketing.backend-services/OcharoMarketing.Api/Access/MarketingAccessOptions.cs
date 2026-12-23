namespace OcharoMarketing.Api.Access;

/// <summary>Names the organization this instance serves: only its members reach the private routes.</summary>
public sealed class MarketingAccessOptions
{
    public const string Section = "Marketing";

    /// <summary>The organization's id at the Identity instance (<c>Marketing:OrganizationId</c>). Required.</summary>
    public Guid OrganizationId { get; set; }
}
