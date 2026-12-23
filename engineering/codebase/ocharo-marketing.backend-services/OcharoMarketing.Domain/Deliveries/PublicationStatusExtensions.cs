using OcharoMarketing.Domain.Deliveries.Enums;
using OcharoMarketing.Domain.Posts.Enums;

namespace OcharoMarketing.Domain.Deliveries;

/// <summary>Extends the publication status with its reading on the calendar.</summary>
public static class PublicationStatusExtensions
{
    /// <summary>Returns the status the operation's plan shows; a held operation leaves its plan planned.</summary>
    /// <param name="status">The operation's status.</param>
    public static ScheduleStatus ToScheduleStatus(this PublicationStatus status) => status switch
    {
        PublicationStatus.Queued => ScheduleStatus.Queued,
        PublicationStatus.Running => ScheduleStatus.Running,
        PublicationStatus.Held => ScheduleStatus.Planned,
        PublicationStatus.Published => ScheduleStatus.Published,
        PublicationStatus.Failed => ScheduleStatus.Failed,
        PublicationStatus.Unknown => ScheduleStatus.Unknown,
        PublicationStatus.Cancelled => ScheduleStatus.Cancelled,
        _ => throw new ArgumentOutOfRangeException(nameof(status), status, "No plan status mirrors this operation."),
    };
}
