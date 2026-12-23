using System.Text.Json.Serialization;

namespace OcharoMarketing.Domain.Deliveries.Enums;

/// <summary>Refers to how far a delivery account's identity is proven.</summary>
public enum ConnectionVerificationStatus
{
    /// <summary>Refers to an account nobody has verified.</summary>
    [JsonStringEnumMemberName("not-verified")]
    NotVerified,

    /// <summary>Refers to an account the provider confirmed.</summary>
    Verified,

    /// <summary>Refers to an account whose last verification failed.</summary>
    [JsonStringEnumMemberName("verification-failed")]
    VerificationFailed,

    /// <summary>Refers to an account verified under settings that changed since.</summary>
    /// <remarks>Read from the settings at answer time; no row stores it.</remarks>
    Stale,
}
