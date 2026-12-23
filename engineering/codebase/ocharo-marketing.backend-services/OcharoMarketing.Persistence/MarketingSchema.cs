namespace OcharoMarketing.Persistence;

/// <summary>Names Marketing's PostgreSQL schema in the product database and the migration set that owns it.</summary>
/// <remarks>The database also holds Desk's and Identity's sets, so Marketing's tables keep to these schemas.</remarks>
public static class MarketingSchema
{
    /// <summary>The schema holding Marketing's tables, the value of <c>{{schema}}</c> in its SQL.</summary>
    public const string Name = "marketing";

    /// <summary>The be sdk migration set over <see cref="Name"/>.</summary>
    public const string MigrationSet = "marketing";

    /// <summary>The kind of owner the set claims <see cref="Name"/> as.</summary>
    public const string Owner = "service";

    /// <summary>The Identity set whose published accounts and organizations a job's requester keys into.</summary>
    public const string IdentitySet = "identity";

    /// <summary>The level of <see cref="IdentitySet"/> that publishes the accounts and organizations.</summary>
    public const int IdentityLevel = 1;

    /// <summary>The schema of the distributed cache with the sign-in sessions; never Desk's <c>cache</c>.</summary>
    public const string CacheSchema = "marketing_cache";
}
