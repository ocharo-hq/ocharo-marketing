using System.Text.Json.Serialization;

namespace OcharoMarketing.Application.Providers.Enums;

/// <summary>Refers to what an operator found in the provider's history.</summary>
public enum ConfirmedOutcomeType
{
    /// <summary>Refers to a post that is on the channel.</summary>
    Sent,

    /// <summary>Refers to a post that never reached the channel.</summary>
    [JsonStringEnumMemberName("not-sent")]
    NotSent,
}
