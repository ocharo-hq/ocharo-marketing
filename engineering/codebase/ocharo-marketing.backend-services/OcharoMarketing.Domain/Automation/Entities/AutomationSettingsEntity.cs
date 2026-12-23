namespace OcharoMarketing.Domain.Automation.Entities;

/// <summary>Represents the workspace's one set of automation settings.</summary>
public sealed class AutomationSettingsEntity
{
    /// <summary>The id of the only row.</summary>
    public const int SingletonId = 1;

    /// <summary>Gets or sets the row's id, always <see cref="SingletonId"/>.</summary>
    public int Id { get; set; } = SingletonId;

    /// <summary>Gets or sets the revision, which grows with every save.</summary>
    public int Revision { get; set; }

    /// <summary>Gets or sets the settings document.</summary>
    public string Json { get; set; } = string.Empty;
}
