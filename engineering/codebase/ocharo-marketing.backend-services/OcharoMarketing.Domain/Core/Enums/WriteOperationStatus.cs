namespace OcharoMarketing.Domain.Core.Enums;

/// <summary>Refers to how far a write a client named has come.</summary>
public enum WriteOperationStatus
{
    /// <summary>Refers to a write whose first request still runs, or stopped without a word.</summary>
    Running,

    /// <summary>Refers to a write whose result every repeat gets.</summary>
    Completed,

    /// <summary>Refers to a paid call whose outcome is lost; it is never made again under the same id.</summary>
    Unknown,
}
