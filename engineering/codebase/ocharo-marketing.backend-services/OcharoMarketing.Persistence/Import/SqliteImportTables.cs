namespace OcharoMarketing.Persistence.Import;

/// <summary>Lists the tables <c>import-sqlite</c> copies, parents first.</summary>
/// <remarks>The store's <c>Metadata</c> rows split between five targets, each row in exactly one.</remarks>
public static class SqliteImportTables
{
    private const string Inquiries = "\"Id\" GLOB 'inquiry:*'";
    private const string Activities = "\"Id\" GLOB 'inquiry-activity:*'";
    private const string Settings = "\"Id\" = 'setting:automation'";
    private const string Stories = "\"Id\" = 'setting:blog-announced'";

    /// <summary>The SQLite tables the import reads past: EF's own bookkeeping.</summary>
    public static IReadOnlySet<string> Ignored { get; } = new HashSet<string>(StringComparer.Ordinal)
    {
        "__EFMigrationsHistory",
        "__EFMigrationsLock",
    };

    /// <summary>Every copied table, parents first.</summary>
    public static IReadOnlyList<ImportTable> All { get; } =
    [
        new("Products", "products",
        [
            Key("Id", "id"), Json("Json", "json"),
            new("Source", "source", ImportColumnType.Text, Expression: """
                CASE WHEN json_extract("Json", '$.sourceRevision') GLOB 'catalogue:*' THEN 'catalogue'
                     WHEN json_extract("Json", '$.sourceRevision') GLOB 'platform:*' THEN 'platform'
                     ELSE 'seed' END
                """),
        ]),
        new("Metadata", "metadata", [Key("Id", "id"), Json("Json", "json")],
            From: $"\"Metadata\" WHERE NOT ({Inquiries} OR {Activities} OR {Settings} OR {Stories})"),
        new("Metadata", "inquiries",
        [
            new("id", "id", ImportColumnType.Text, Expression: "substr(\"Id\", 9)"),
            Field("fingerprint", "fingerprint"), Field("name", "name"), Field("contactMethod", "contact_method"),
            Field("contact", "contact"), Field("message", "message"), Field("sourcePath", "source_path"),
            Field("productId", "product_id", isNullable: true),
            new("productUnverified", "is_product_unverified", ImportColumnType.Boolean, Expression: "0"),
            Field("consent", "has_consent", ImportColumnType.Boolean), Field("status", "status"),
            Field("revision", "revision", ImportColumnType.Integer), Field("note", "note", isNullable: true),
            Field("assignedTo", "assigned_to", isNullable: true),
            Field("followUpAt", "follow_up_at", ImportColumnType.OffsetText, true),
            Field("nextStep", "next_step", isNullable: true),
            Field("createdAt", "created_at", ImportColumnType.OffsetText),
            Field("updatedAt", "updated_at", ImportColumnType.OffsetText, true),
        ], From: $"\"Metadata\" WHERE {Inquiries}"),
        new("Metadata", "inquiry_activities",
        [
            new("inquiryId", "inquiry_id", ImportColumnType.Text,
                Expression: "substr(\"Id\", 18, length(\"Id\") - 28)"),
            Field("revision", "revision", ImportColumnType.Integer),
            Field("recordedAt", "recorded_at", ImportColumnType.OffsetText), Field("actor", "actor"),
            Field("status", "status"), Field("note", "note", isNullable: true),
            Field("assignedTo", "assigned_to", isNullable: true),
            Field("followUpAt", "follow_up_at", ImportColumnType.OffsetText, true),
            Field("nextStep", "next_step", isNullable: true),
        ], KeyCount: 2, From: $"\"Metadata\" WHERE {Activities}"),
        new("Metadata", "automation_settings",
        [
            new("id", "id", ImportColumnType.Integer, Expression: "1"),
            new("revision", "revision", ImportColumnType.Integer, Expression: "1"), Json("Json", "json"),
        ], From: $"\"Metadata\" WHERE {Settings}"),
        new("Metadata", "announced_stories",
        [
            new("link", "link", ImportColumnType.Text, Expression: "story.key"),
            new("draftId", "draft_id", ImportColumnType.Text, Expression: "story.value"),
        ], From: $"\"Metadata\", json_each(\"Metadata\".\"Json\") AS story WHERE \"Metadata\".{Stories}"),
        new("Assets", "assets",
        [
            Key("Id", "id"), Json("Json", "json"), Text("BlobPath", "blob_path"), Text("FileId", "file_id", true),
            Recorded("createdAt", "created_at"),
            Field("archivedAt", "archived_at", ImportColumnType.OffsetText, true),
        ]),
        new("Drafts", "drafts",
        [
            Key("Id", "id"), Number("Revision", "revision"), Number("ApprovedRevision", "approved_revision", true),
            Json("Json", "json"), Recorded("updatedAt", "updated_at"),
            Field("archivedAt", "archived_at", ImportColumnType.OffsetText, true),
        ]),
        new("DraftRevisions", "draft_revisions",
            [Key("Id", "id"), Text("DraftId", "draft_id"), Number("Revision", "revision"), Json("Json", "json")]),
        new("ExportFiles", "export_files",
        [
            Key("DraftId", "draft_id"), Number("Revision", "revision"), Text("Sha256", "sha256"),
            Text("FileId", "file_id"),
        ], KeyCount: 2),
        new("Schedules", "schedules",
        [
            Key("Id", "id"), Text("DraftId", "draft_id"), Number("DraftRevision", "draft_revision"),
            Milliseconds("ScheduledAt", "scheduled_at"), Text("Status", "status"), Json("Json", "json"),
            Field("channel", "channel"),
        ], From: "\"Schedules\" ORDER BY rowid"),
        new("GenerationJobs", "generation_jobs",
        [
            Key("Id", "id"), Text("Kind", "kind"), Text("Status", "status"), Json("PayloadJson", "payload_json"),
            Json("Json", "json"), Milliseconds("CreatedAt", "created_at"),
            Milliseconds("LeaseExpiresAt", "lease_expires_at", true), Text("ClaimToken", "claim_token", true),
            Number("Attempts", "attempts"), Json("CheckpointJson", "checkpoint_json", true),
            Identity("RequestedBySubject", "requested_by_subject"),
            Identity("RequestedInOrganization", "requested_in_organization"),
        ]),
        new("DeliveryConnections", "delivery_connections",
        [
            Key("Id", "id"), Number("Revision", "revision"), Text("VerificationStatus", "verification_status"),
            Text("SafeMessage", "safe_message"), Text("ConfigurationStamp", "configuration_stamp"),
            Json("Json", "json"),
        ]),
        new("PublicationOperations", "publication_operations",
        [
            Key("Id", "id"), Text("ScheduleId", "schedule_id"), Text("Provider", "provider"),
            Text("ConnectionId", "connection_id"), Number("ConnectionRevision", "connection_revision"),
            Text("ConfigurationStamp", "configuration_stamp"), Text("Status", "status"),
            Milliseconds("DueAt", "due_at"), Text("ClaimToken", "claim_token", true),
            Milliseconds("LeaseExpiresAt", "lease_expires_at", true),
            Milliseconds("DispatchStartedAt", "dispatch_started_at", true), Number("Attempts", "attempts"),
            Json("Json", "json"),
        ]),
        new("MetricObservations", "metric_observations",
        [
            Key("Id", "id"), Text("ScheduleId", "schedule_id"), Text("Name", "name"),
            Milliseconds("RecordedAt", "recorded_at"), Json("Json", "json"),
        ]),
        new("MetricReadAttempts", "metric_read_attempts",
        [
            Key("Id", "id"), Text("Purpose", "purpose"), Text("ScheduleId", "schedule_id"),
            Milliseconds("AttemptedAt", "attempted_at"), Json("Json", "json"),
        ]),
        new("SourceAnalyses", "source_analyses",
        [
            Key("Id", "id"), Number("Revision", "revision"), Text("Status", "status"), Text("Provider", "provider"),
            Text("Model", "model", true), Text("Locale", "locale"), Text("Prompt", "prompt"),
            Json("SourcesJson", "sources_json"), Text("RequestFingerprint", "request_fingerprint"),
            Text("SuggestedText", "suggested_text", true), Text("ReviewedText", "reviewed_text", true),
            Text("Message", "message"), Offset("CreatedAt", "created_at"), Offset("UpdatedAt", "updated_at"),
            Offset("ReviewedAt", "reviewed_at", true),
        ]),
    ];

    private static ImportColumn Key(string source, string target) => new(source, target, ImportColumnType.Text);

    private static ImportColumn Text(string source, string target, bool isNullable = false) =>
        new(source, target, ImportColumnType.Text, isNullable);

    private static ImportColumn Json(string source, string target, bool isNullable = false) =>
        new(source, target, ImportColumnType.Document, isNullable);

    private static ImportColumn Number(string source, string target, bool isNullable = false) =>
        new(source, target, ImportColumnType.Integer, isNullable);

    private static ImportColumn Milliseconds(string source, string target, bool isNullable = false) =>
        new(source, target, ImportColumnType.UnixMilliseconds, isNullable);

    private static ImportColumn Offset(string source, string target, bool isNullable = false) =>
        new(source, target, ImportColumnType.OffsetText, isNullable);

    /// <summary>A column the store keeps only as a member of its row's document.</summary>
    private static ImportColumn Field(
        string member, string target, ImportColumnType kind = ImportColumnType.Text, bool isNullable = false) =>
        new(member, target, kind, isNullable, $"json_extract(\"Json\", '$.{member}')");

    /// <summary>An instant a list orders by; the earliest one when the row's document never recorded it.</summary>
    private static ImportColumn Recorded(string member, string target) =>
        new(member, target, ImportColumnType.OffsetText,
            Expression: $"COALESCE(json_extract(\"Json\", '$.{member}'), '1970-01-01T00:00:00+00:00')");

    private static ImportColumn Identity(string source, string target) =>
        new(source, target, ImportColumnType.IdentityId, IsNullable: true);
}
