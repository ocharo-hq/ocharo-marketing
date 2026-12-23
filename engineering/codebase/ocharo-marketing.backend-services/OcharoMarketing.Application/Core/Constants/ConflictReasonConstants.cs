namespace OcharoMarketing.Application.Core.Constants;

/// <summary>Holds the reasons a 409 names, so a client acts on them and never reads the sentence.</summary>
public static class ConflictReasonConstants
{
    /// <summary>The record changed since the client read it.</summary>
    public const string StaleRevision = "stale_revision";

    /// <summary>The plan stands at another time than the one the client named.</summary>
    public const string ScheduleChanged = "schedule_changed";

    /// <summary>The id the client made already names other input.</summary>
    public const string OperationReused = "operation_reused";

    /// <summary>The first request with this operation id still runs.</summary>
    public const string OperationRunning = "operation_running";

    /// <summary>The outcome of a paid call is lost, so it is never made again under this id.</summary>
    public const string OperationUnknown = "operation_unknown";

    /// <summary>Another update holds the rows or the work.</summary>
    public const string WorkspaceBusy = "workspace_busy";

    /// <summary>The catalogue no longer lists the product.</summary>
    public const string ProductWithdrawn = "product_withdrawn";

    /// <summary>An enquiry names a piece that is not published.</summary>
    public const string ProductUnpublished = "product_unpublished";

    /// <summary>The post is archived.</summary>
    public const string DraftArchived = "draft_archived";

    /// <summary>The named revision is not the approved one.</summary>
    public const string DraftNotApproved = "draft_not_approved";

    /// <summary>A plan holds the post back from archive or delete.</summary>
    public const string DraftPlanned = "draft_planned";

    /// <summary>The post is already planned for this channel and time.</summary>
    public const string SlotTaken = "slot_taken";

    /// <summary>The plan was cancelled.</summary>
    public const string PlanCancelled = "plan_cancelled";

    /// <summary>The plan already has a delivery.</summary>
    public const string PlanQueued = "plan_queued";

    /// <summary>The plan is not open, is past, or is of another channel or revision.</summary>
    public const string PlanNotQueueable = "plan_not_queueable";

    /// <summary>Sending began or ended, so the plan can neither move nor be cancelled.</summary>
    public const string DeliveryStarted = "delivery_started";

    /// <summary>The delivery was settled or queued again meanwhile.</summary>
    public const string DeliverySettled = "delivery_settled";

    /// <summary>The channel does not take this caption, image or number of images.</summary>
    public const string LimitBreached = "limit_breached";

    /// <summary>A selected image no longer exists.</summary>
    public const string ImageMissing = "image_missing";

    /// <summary>A selected image is archived.</summary>
    public const string ImageArchived = "image_archived";

    /// <summary>Records still use the image.</summary>
    public const string ImageInUse = "image_in_use";

    /// <summary>The image is not the one the analysis read.</summary>
    public const string ImageChanged = "image_changed";

    /// <summary>The image's stored bytes are missing or damaged.</summary>
    public const string ImageUnavailable = "image_unavailable";

    /// <summary>The stored export's bytes are missing or damaged.</summary>
    public const string ExportUnavailable = "export_unavailable";

    /// <summary>A provider, delivery, metric reads or an address is switched off or not set up.</summary>
    public const string NotConfigured = "not_configured";

    /// <summary>The channel has no delivery.</summary>
    public const string ChannelUnsupported = "channel_unsupported";

    /// <summary>The account's verification changed; it must be verified or read again.</summary>
    public const string ConnectionChanged = "connection_changed";

    /// <summary>The provider refused the account.</summary>
    public const string ConnectionRefused = "connection_refused";

    /// <summary>The plan has no final receipt of ours to read.</summary>
    public const string ReceiptMissing = "receipt_missing";

    /// <summary>The analysis has no finished text to review.</summary>
    public const string AnalysisNotReady = "analysis_not_ready";

    /// <summary>The worker lost its claim; no client sees this one.</summary>
    public const string ClaimLost = "claim_lost";
}
