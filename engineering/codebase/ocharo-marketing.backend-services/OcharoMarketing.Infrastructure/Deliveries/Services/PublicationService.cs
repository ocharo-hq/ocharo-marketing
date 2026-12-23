using System.Globalization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OcharoMarketing.Application.Assets.Services;
using OcharoMarketing.Application.Core;
using OcharoMarketing.Application.Core.Constants;
using OcharoMarketing.Application.Core.Errors;
using OcharoMarketing.Application.Deliveries.Models;
using OcharoMarketing.Application.Deliveries.Repositories;
using OcharoMarketing.Application.Generations.Services;
using OcharoMarketing.Application.Posts.Repositories;
using OcharoMarketing.Application.Products.Repositories;
using OcharoMarketing.Application.Providers;
using OcharoMarketing.Application.Providers.Enums;
using OcharoMarketing.Domain.Core;
using OcharoMarketing.Domain.Core.Extensions;
using OcharoMarketing.Domain.Deliveries.Enums;
using OcharoMarketing.Domain.Posts.Enums;
using OcharoMarketing.Infrastructure.Deliveries.Settings;
using OcharoMarketing.Infrastructure.Posts.Services;
using OcharoMarketing.Infrastructure.Products.Services;
using OcharoMarketing.Infrastructure.Providers;
using WoD.Sdk.Beta.Be.Foundation.Errors;

namespace OcharoMarketing.Infrastructure.Deliveries.Services;

/// <summary>Authorizes frozen delivery snapshots and coordinates guarded broker effects.</summary>
public sealed partial class PublicationService(
    IDeliveryRepository delivery,
    IPostRepository repository,
    IProductRepository products,
    IAssetService assets,
    IExternalMarketingService external,
    DeliveryPolicy policy,
    IOptionsMonitor<PublicationSettings> publication,
    IEnumerable<IProviderVerificationBroker> verifiers,
    IEnumerable<ISocialPublishingBroker> publishers,
    TimeProvider time,
    ILogger<PublicationService> logger)
{
    /// <summary>The longest wait between two attempts the provider named no wait for.</summary>
    private static readonly TimeSpan MaximumRetryDelay = TimeSpan.FromMinutes(30);

    public DeliverySettingsModel Settings => policy.Settings;

    public async Task<IReadOnlyList<ConnectionModel>> ConnectionsAsync(CancellationToken ct)
    {
        var result = new List<ConnectionModel>();
        foreach (var original in external.GetConnections())
        {
            var configured = policy.Destination(original.Id);
            if (configured is null)
            {
                result.Add(original with { SafeMessage = original.Id switch {
                    "instagram" =>
                        "Publishing is blocked until the reviewed JPEG and public hosting workflow is verified.",
                    "whatsapp" =>
                        "Customer messaging is unavailable until consent and template/window review are implemented.",
                    _ => null } });
                continue;
            }
            var stored = await delivery.FindConnectionAsync(original.Id, ct);
            var identity = stored is null ? null : MarketingJson.Read<DeliveryIdentityModel>(stored.Json);
            var verified = configured.Configured
                && stored is not null
                && stored.VerificationStatus == ConnectionVerificationStatus.Verified
                && stored.ConfigurationStamp == configured.ConfigurationStamp;
            result.Add(original with { Status = configured.Configured ? "configured" : "not-configured",
                ConnectionRevision = stored?.Revision ?? 0,
                Capabilities = verified ? identity!.Capabilities : original.Capabilities,
                VerificationStatus = verified
                    ? ConnectionVerificationStatus.Verified
                    : stored is null
                        ? ConnectionVerificationStatus.NotVerified
                        : configured.ReloadRequired || stored.ConfigurationStamp != configured.ConfigurationStamp
                            ? ConnectionVerificationStatus.Stale
                            : stored.VerificationStatus,
                ExecutionEnabled = verified && configured.PublishEnabled && Settings.PublishingEnabled,
                MetricReadsEnabled = verified && configured.MetricReadsEnabled && Settings.MetricReadsEnabled,
                AccountId = identity?.AccountId,
                DestinationId = identity?.DestinationId,
                DisplayName = identity?.DisplayName,
                VerifiedAt = identity?.VerifiedAt,
                CanVerify = configured.Configured
                    && (configured.PublishEnabled || configured.MetricReadsEnabled)
                    && Settings.AccountVerificationEnabled,
                SafeMessage = configured.ReloadRequired
                    ? "Server account or credential settings changed. Restart the local app and verify the "
                        + "account again."
                    : verified ? "Account and destination were verified. Execution still requires explicit queue "
                        + "authorization."
                    : stored?.VerificationStatus == ConnectionVerificationStatus.VerificationFailed
                        ? stored.SafeMessage
                        : configured.Configured
                            ? "Explicit read-only account verification is required before queueing."
                            : "Configure the account, destination and credentials on the server." });
        }
        return result;
    }

    public async Task<ConnectionModel> VerifyAsync(string connectionId, CancellationToken ct)
    {
        var configured = policy.Destination(connectionId)
            ?? throw new AppException(
                MarketingErrors.Conflict(
                    ConflictReasonConstants.ChannelUnsupported,
                    "This provider has no verified delivery setup pathway yet."));
        if (!Settings.AccountVerificationEnabled
            || !configured.Configured
            || !(configured.PublishEnabled || configured.MetricReadsEnabled))
            throw new AppException(
                MarketingErrors.Conflict(
                    ConflictReasonConstants.NotConfigured,
                    "Read-only account verification is disabled or the server connection is incomplete."));
        var verifier = verifiers.Single(x => x.Provider == configured.Provider);
        var result = await verifier.VerifyAsync(new(configured.DestinationId, configured.AccountId), ct);
        // No answer proves nothing about the account, so the stored verification stands.
        if (result.Outcome == BrokerOutcome.Unavailable)
            throw new AppException(
                MarketingErrors.Unavailable(
                    result.Message + " The saved verification is unchanged; try again shortly."));
        if (result.Outcome != BrokerOutcome.Succeeded || result.Identity is null)
        {
            var held = await delivery.RevokeConnectionAsync(connectionId, result.Message, time.GetUtcNow(), ct);
            throw new AppException(MarketingErrors.Conflict(
                ConflictReasonConstants.ConnectionRefused,
                result.Message + HeldNote(held)));
        }
        if (result.Provider != configured.Provider
            || result.Identity.AccountId != configured.AccountId
            || result.Identity.DestinationId != configured.DestinationId)
        {
            var held = await delivery.RevokeConnectionAsync(
                connectionId,
                "Provider identity no longer matches the configured account/destination.",
                time.GetUtcNow(),
                ct);
            throw new AppException(
                MarketingErrors.Conflict(
                    ConflictReasonConstants.ConnectionRefused,
                    "Provider identity differs from the configured numeric account/destination. Update server "
                        + "binding and verify again." + HeldNote(held)));
        }
        if (policy.Destination(connectionId)?.ConfigurationStamp != configured.ConfigurationStamp
            || !Settings.AccountVerificationEnabled)
            throw new AppException(
                MarketingErrors.Conflict(
                    ConflictReasonConstants.ConnectionChanged,
                    "Connection settings changed during verification. Verify the current configuration again."));
        var saved = await delivery.SaveVerifiedConnectionAsync(
            new(connectionId, configured.Provider, 0, result.Identity.AccountId,
                result.Identity.DestinationId,
                result.Identity.DisplayName,
                result.Identity.Capabilities.ToArray(),
                result.Identity.VerifiedAt,
                result.Identity.Username),
            configured.ConfigurationStamp,
            time.GetUtcNow(),
            ct);
        return (await ConnectionsAsync(ct)).Single(x => x.Id == connectionId) with { HeldCount = saved.HeldCount };
    }

    private static string HeldNote(int held) => held switch
    {
        0 => "",
        1 => " 1 queued post was held.",
        _ => $" {held} queued posts were held.",
    };

    public async Task<PublicationOperationModel> QueueAsync(
        string scheduleId,
        QueuePublicationInput input,
        CancellationToken ct)
    {
        if (!Guid.TryParse(input.OperationId, out _))
            throw new AppException(MarketingErrors.Invalid("Provide a new UUID for this explicit queue action."));
        var previous = await delivery.FindOperationAsync(scheduleId, ct);
        if (previous?.Id == input.OperationId)
        {
            // A repeat finds its delivery, whose time a move since then took along.
            if (previous.ConnectionId == input.ConnectionId
                && previous.ConnectionRevision == input.ExpectedConnectionRevision
                && previous.Snapshot.Draft.Revision == input.ExpectedDraftRevision)
                return previous;
            throw new AppException(MarketingErrors.Conflict(
                ConflictReasonConstants.OperationReused,
                "This operation id already names another delivery. Queue the plan under a new id."));
        }

        var schedule = await delivery.FindScheduleAsync(scheduleId, ct)
            ?? throw new AppException(MarketingErrors.NotFound("Plan not found."));
        // The person authorizes the time they saw, never one a colleague chose since.
        if (schedule.ScheduledAt.ToUnixTimeMilliseconds() != input.ExpectedScheduledAt.ToUnixTimeMilliseconds())
            throw new AppException(MarketingErrors.ScheduleChanged(schedule.ScheduledAt));
        if (previous is { CanQueueAgain: false })
            throw new AppException(
                MarketingErrors.Conflict(
                    ConflictReasonConstants.PlanQueued,
                    "This plan already has a terminal or authorized operation. Create a new plan for another "
                        + "authorization."));
        var configured = policy.Destination(input.ConnectionId)
            ?? throw new AppException(
                MarketingErrors.Conflict(
                    ConflictReasonConstants.ChannelUnsupported,
                    "This channel is not enabled for automatic publication. Instagram requires reviewed public "
                        + "JPEG delivery; WhatsApp requires consent and messaging setup."));
        if (!Settings.PublishingEnabled || !configured.PublishEnabled || !configured.Configured)
            throw new AppException(
                MarketingErrors.Conflict(
                    ConflictReasonConstants.NotConfigured,
                    "Publishing is disabled or this server connection is incomplete. The saved plan remains manual."));
        var connection = await delivery.FindConnectionAsync(input.ConnectionId, ct);
        if (connection is null
            || connection.VerificationStatus != ConnectionVerificationStatus.Verified
            || connection.Revision != input.ExpectedConnectionRevision
            || connection.ConfigurationStamp != configured.ConfigurationStamp)
            throw new AppException(
                MarketingErrors.Conflict(
                    ConflictReasonConstants.ConnectionChanged,
                    "Verify the current account and review its connection revision before queueing."));
        var identity = MarketingJson.Read<DeliveryIdentityModel>(connection.Json);
        // A post an operator found unsent is late by nature: it may still go out within the allowed lateness.
        var latest = previous?.Receipt?.Confirmation is { Outcome: ConfirmedOutcomeType.NotSent }
            ? time.GetUtcNow() - publication.CurrentValue.MaximumLateness
            : time.GetUtcNow();
        if (schedule.Status != ScheduleStatus.Planned
            || schedule.Channel.ToText() != identity.Provider
            || schedule.DraftRevision != input.ExpectedDraftRevision
            || schedule.ScheduledAt <= latest)
            throw new AppException(
                MarketingErrors.Conflict(
                    ConflictReasonConstants.PlanNotQueueable,
                    "Choose a future planned entry matching this channel and reviewed revision."));
        var draft = await repository.FindDraftAsync(schedule.DraftId, ct)
            ?? throw new AppException(MarketingErrors.NotFound("Draft not found."));
        if (draft.ArchivedAt is not null)
            throw new AppException(MarketingErrors.Conflict(
                ConflictReasonConstants.DraftArchived,
                "This post is archived. Restore it first."));
        if (draft.Revision != input.ExpectedDraftRevision || draft.ApprovedRevision != draft.Revision)
            throw new AppException(
                MarketingErrors.Conflict(
                    ConflictReasonConstants.DraftNotApproved,
                    "The draft changed or approval expired. Review it and create a new plan."));
        if (await products.FindProductAsync(draft.ProductId, ct) is { } product) ProductRules.RequireListed(product);
        var artwork = ChannelMediaLimits.Of(schedule.Channel);
        if (draft.MediaIds.Length > artwork.MaximumImages)
            throw new AppException(
                MarketingErrors.Conflict(
                    ConflictReasonConstants.LimitBreached,
                    "This delivery pathway supports text or one photo. Select one image; no carousel is implied."));
        var limits = ChannelLimits.Of(schedule.Channel);
        var hasPhoto = draft.MediaIds.Length > 0;
        if (string.IsNullOrWhiteSpace(draft.Caption) || !limits.Fits(draft.Caption, hasPhoto))
            throw new AppException(
                MarketingErrors.Conflict(
                    ConflictReasonConstants.LimitBreached,
                    $"Review a nonempty caption within this pathway's {limits.MaximumFor(hasPhoto)}-character limit; "
                        + "it will not be truncated."));
        var media = new List<DeliveryAssetModel>();
        foreach (var id in draft.MediaIds)
        {
            var asset = await assets.ReadAsync(id, ct);
            if (!ChannelMediaLimits.Takes(asset.Asset.ContentType))
                throw new AppException(MarketingErrors.Conflict(
                    ConflictReasonConstants.LimitBreached,
                    "The reviewed delivery photo must be PNG or JPEG."));
            if (asset.Bytes.Length > artwork.MaximumBytes)
                throw new AppException(
                    MarketingErrors.Conflict(
                        ConflictReasonConstants.LimitBreached,
                        "The reviewed photo exceeds this provider's supported upload limit."));
            media.Add(new(id, asset.Asset.Sha256, asset.Asset.ContentType, asset.Asset.FileName));
        }
        var capability = media.Count == 0 ? "text" : "photo";
        if (!identity.Capabilities.Contains(capability))
            throw new AppException(
                MarketingErrors.Conflict(
                    ConflictReasonConstants.LimitBreached,
                    "The verified account lacks the required publication capability."));
        var now = time.GetUtcNow();
        var operation = new PublicationOperationModel(
            input.OperationId,
            scheduleId,
            identity.Provider,
            identity.ConnectionId,
            identity.Revision,
            PublicationStatus.Queued,
            "authorized",
            schedule.ScheduledAt,
            now,
            null,
            now,
            "Explicitly authorized for the frozen destination and revision.",
            null,
            new(draft, identity, media.ToArray()));
        return await delivery.QueueAsync(operation, configured.ConfigurationStamp, ct);
    }

    public async Task<bool> ProcessNextAsync(CancellationToken ct)
    {
        var now = time.GetUtcNow();
        await delivery.RecoverExpiredAsync(now, ct);
        if (!Settings.PublishingEnabled)
        {
            await delivery.HoldQueuedAsync(
                null,
                "Publishing was disabled. Authorization is revoked; queue the post again to authorize delivery.",
                now,
                ct);
            return false;
        }
        foreach (var provider in new[] { "telegram", "x" })
            if (policy.Destination(provider) is not { Configured: true, PublishEnabled: true })
                await delivery.HoldQueuedAsync(
                    provider,
                    "Connection execution was disabled. Queue the post again after setup and review.",
                    now,
                    ct);
        var settings = publication.CurrentValue;
        var claim = await delivery.ClaimDueAsync(now, settings.ClaimLease, ct);
        if (claim is null) return false;

        if (now - claim.Operation.DueAt > settings.MaximumLateness)
            await FinishAsync(
                claim,
                PublicationStatus.Held,
                $"Missed its slot: it was due more than {Hours(settings.MaximumLateness)} ago, so it was not sent. "
                    + "Plan a new time.");
        else if (await PrepareAsync(claim, ct) is { } media)
            await SendAsync(claim, media, ct);
        return true;
    }

    /// <summary>Reads what a post needs and marks its dispatch; none when it cannot go out now.</summary>
    private async Task<IReadOnlyList<SocialMediaAsset>?> PrepareAsync(PublicationClaim claim, CancellationToken ct)
    {
        try
        {
            await GuardAsync(claim, ct);
            var media = new List<SocialMediaAsset>();
            foreach (var item in claim.Operation.Snapshot.Media)
            {
                var asset = await assets.ReadAsync(item.AssetId, ct);
                if (asset.Asset.Sha256 != item.Sha256 || asset.Asset.ContentType != item.ContentType)
                    throw new AppException(
                        MarketingErrors.Conflict(
                            ConflictReasonConstants.ImageUnavailable,
                            "The frozen delivery media failed its integrity check."));
                media.Add(new(asset.Bytes, item.ContentType, item.FileName));
            }
            await GuardAsync(claim, ct);
            await delivery.MarkDispatchAsync(claim, time.GetUtcNow(), ct);
            return media;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            await ReturnAsync(claim, claim.Operation.Receipt);
            throw;
        }
        catch (Exception exception) when (IsTransient(exception))
        {
            await RetryAsync(
                claim,
                exception is AppException safe ? safe.Message : "The post could not be prepared.",
                null,
                claim.Operation.Receipt);
        }
        catch (Exception exception)
        {
            await FinishAsync(
                claim,
                PublicationStatus.Held,
                exception is AppException safe
                    ? safe.Message
                    : "Delivery preparation failed before dispatch. Review the connection and artwork, then "
                        + "queue the post again.");
        }
        return null;
    }

    /// <summary>Sends a dispatched post once and saves what the provider proved about it.</summary>
    private async Task SendAsync(
        PublicationClaim claim,
        IReadOnlyList<SocialMediaAsset> media,
        CancellationToken stopping)
    {
        // Cutting a post off makes its outcome unknown, so a stopping service first gives it a short grace.
        using var call = new CancellationTokenSource();
        using var grace = stopping.Register(() => call.CancelAfter(publication.CurrentValue.ShutdownGrace));
        SocialPublishResult? result = null;
        try
        {
            result = await publishers.Single(x => x.Provider == claim.Operation.Provider).PublishAsync(
                new(claim.Operation.Snapshot.Identity.DestinationId, claim.Operation.Snapshot.Draft.Caption, media,
                    ResumeReceipt: claim.Operation.Receipt,
                    // A stop never cuts off a step's own record: what the step proves depends on it.
                    SaveCheckpointAsync: async (receipt, _) =>
                    {
                        await GuardAsync(claim, CancellationToken.None);
                        await delivery.CheckpointAsync(claim, receipt, time.GetUtcNow(), CancellationToken.None);
                    },
                    AccountId: claim.Operation.Snapshot.Identity.AccountId), call.Token);
        }
        catch (Exception exception)
        {
            LogPublicationInterrupted(claim.Id, exception.GetType().Name);
        }

        if (result is { Outcome: BrokerOutcome.Unavailable })
        {
            var resume = result.Receipt is { Stage: "media_uploaded" } ? result.Receipt : null;
            if (result.Code == ProviderHttpTransport.StoppedCode) await ReturnAsync(claim, resume);
            else await RetryAsync(claim, result.Message, result.RetryAfter, resume);
            return;
        }

        var status = result?.Outcome switch
        {
            BrokerOutcome.Succeeded when ValidReceipt(claim.Operation, result.Receipt) => PublicationStatus.Published,
            BrokerOutcome.Rejected or BrokerOutcome.Unsupported => PublicationStatus.Failed,
            _ => PublicationStatus.Unknown
        };
        await FinishAsync(
            claim,
            status,
            status == PublicationStatus.Unknown
                ? "The final outcome is uncertain. Check the channel, then confirm whether the post went out; it is "
                    + "never sent again by itself."
                : result!.Message,
            result?.Receipt);
    }

    /// <summary>Gives back a post a stop left unsent, so the next start takes it at once.</summary>
    private Task ReturnAsync(PublicationClaim claim, ProviderReceipt? resume) =>
        delivery.ReleaseAsync(
            claim,
            null,
            "The service restarted before sending; the post goes out when it is back.",
            resume,
            time.GetUtcNow(),
            CancellationToken.None);

    /// <summary>Queues an unsent post's next attempt, or holds it when no attempt is left in its slot.</summary>
    private async Task RetryAsync(PublicationClaim claim, string reason, TimeSpan? wait, ProviderReceipt? resume)
    {
        var settings = publication.CurrentValue;
        var now = time.GetUtcNow();
        var delay = wait ?? Backoff(settings.RetryDelay, claim.Attempt);
        if (claim.Attempt >= settings.MaximumAttempts
            || now + delay - claim.Operation.DueAt > settings.MaximumLateness)
        {
            await FinishAsync(
                claim,
                PublicationStatus.Held,
                reason + " No attempt is left in the post's slot; plan a new time.");
            return;
        }

        await delivery.ReleaseAsync(
            claim,
            now + delay,
            reason + " The post is tried again shortly.",
            resume,
            now,
            CancellationToken.None);
        LogPublicationRetried(claim.Id, claim.Attempt, settings.MaximumAttempts, (long)delay.TotalMilliseconds);
    }

    private Task FinishAsync(
        PublicationClaim claim,
        PublicationStatus status,
        string message,
        ProviderReceipt? receipt = null)
    {
        return delivery.FinishAsync(
            claim,
            status,
            message,
            receipt,
            time.GetUtcNow(),
            CancellationToken.None);
    }

    private static TimeSpan Backoff(TimeSpan first, int attempt)
    {
        var delay = first * Math.Pow(2, Math.Min(attempt, 16) - 1);
        return delay < MaximumRetryDelay ? delay : MaximumRetryDelay;
    }

    private static string Hours(TimeSpan span) =>
        span.TotalHours.ToString("0.#", CultureInfo.InvariantCulture) + " h";

    /// <summary>Tells whether a preparation failure is the file store or the network, not the post.</summary>
    private static bool IsTransient(Exception exception) =>
        exception is HttpRequestException or TimeoutException or IOException or OperationCanceledException
        || exception is AppException { Error: var error }
            && MarketingErrors.IsMarked(error, MarketingErrors.UnavailableKey);

    private async Task GuardAsync(PublicationClaim claim, CancellationToken ct)
    {
        var configured = policy.Destination(claim.Operation.ConnectionId);
        if (!Settings.PublishingEnabled || configured is not { Configured: true, PublishEnabled: true }
            || configured.AccountId != claim.Operation.Snapshot.Identity.AccountId
                || configured.DestinationId != claim.Operation.Snapshot.Identity.DestinationId
            || !await delivery.ConnectionMatchesAsync(claim, configured.ConfigurationStamp, ct))
            throw new AppException(
                MarketingErrors.Conflict(
                    ConflictReasonConstants.ConnectionChanged,
                    "Publishing authorization or the verified account changed. This operation cannot dispatch."));
    }

    private static bool ValidReceipt(PublicationOperationModel operation, ProviderReceipt? receipt)
    {
        if (receipt is null
            || receipt.Provider != operation.Provider
            || receipt.Stage != "published"
            || string.IsNullOrWhiteSpace(receipt.ExternalId))
            return false;
        if (operation.Provider == "telegram")
            return receipt.RelatedIds?.GetValueOrDefault("chat_id") == operation.Snapshot.Identity.DestinationId;
        return operation.Provider == "x"
            && receipt.RelatedIds?.GetValueOrDefault("account_id") == operation.Snapshot.Identity.AccountId;
    }

    [LoggerMessage(EventId = 3101, Level = LogLevel.Warning,
        Message = "Publication {OperationId} was not sent, attempt {Attempt} of {MaxAttempts}; "
            + "it retries in {DelayMs}ms")]
    private partial void LogPublicationRetried(string operationId, int attempt, int maxAttempts, long delayMs);

    [LoggerMessage(EventId = 3102, Level = LogLevel.Warning,
        Message = "Publication {OperationId} was interrupted by {ExceptionType}; an operator settles its outcome")]
    private partial void LogPublicationInterrupted(string operationId, string exceptionType);
}
