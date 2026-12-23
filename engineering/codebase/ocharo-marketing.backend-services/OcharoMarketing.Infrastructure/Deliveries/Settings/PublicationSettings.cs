namespace OcharoMarketing.Infrastructure.Deliveries.Settings;

/// <summary>Holds the <c>Marketing:Publication</c> section: the limits of a due post's delivery.</summary>
public sealed class PublicationSettings
{
    /// <summary>The section name.</summary>
    public const string SectionName = "Marketing:Publication";

    /// <summary>Gets how late a post may still go out; a later one is held. Above zero. Read live.</summary>
    public TimeSpan MaximumLateness { get; init; } = TimeSpan.FromHours(6);

    /// <summary>Gets how often an unsent post is tried before it is held; at least 1. Read live.</summary>
    public int MaximumAttempts { get; init; } = 10;

    /// <summary>Gets the wait before the second attempt, doubled for each later one; above zero. Read live.</summary>
    public TimeSpan RetryDelay { get; init; } = TimeSpan.FromMinutes(1);

    /// <summary>Gets how long a worker holds a claimed post; above a provider call's 5 minutes. Read live.</summary>
    public TimeSpan ClaimLease { get; init; } = TimeSpan.FromMinutes(10);

    /// <summary>Gets how long a stopping service waits for a post on its way; zero to below 30 s. Read live.</summary>
    public TimeSpan ShutdownGrace { get; init; } = TimeSpan.FromSeconds(5);
}
