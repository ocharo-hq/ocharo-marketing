using OcharoMarketing.Application.Automation.Models;
using OcharoMarketing.Application.Core;
using OcharoMarketing.Application.Core.Constants;
using OcharoMarketing.Application.Core.Errors;
using OcharoMarketing.Application.Deliveries.Repositories;
using OcharoMarketing.Application.Operations.Constants;
using OcharoMarketing.Application.Operations.Models;
using OcharoMarketing.Application.Operations.Repositories;
using OcharoMarketing.Application.Posts.Repositories;
using OcharoMarketing.Domain.Core;
using OcharoMarketing.Domain.Core.Constants;
using OcharoMarketing.Domain.Core.Enums;
using OcharoMarketing.Domain.Core.Extensions;
using OcharoMarketing.Infrastructure.Automation.Services;
using OcharoMarketing.Infrastructure.Deliveries.Services;
using WoD.Sdk.Beta.Be.Foundation.Errors;

namespace OcharoMarketing.Infrastructure.Operations.Services;

/// <summary>Channel strategy, recorded engagement and local monitoring; never contacts a social provider.</summary>
public sealed class OperationsService(
    IOperationsRepository records,
    IPostRepository posts,
    IDeliveryRepository delivery,
    AutomationService automation,
    AutomationRunner runner,
    DeliveryPolicy policy,
    WorkerHealthService workers,
    TimeProvider time)
{
    /// <summary>How long after its time a waiting delivery counts as late.</summary>
    private static readonly TimeSpan LateDelivery = TimeSpan.FromMinutes(5);

    public async Task<ChannelStrategyModel[]> ChannelsAsync(CancellationToken ct)
    {
        var values = (await records.ListAsync("channel:", ct))
            .Select(MarketingJson.Read<ChannelStrategyModel>)
            .ToDictionary(x => x.Channel);
        return ChannelConstants.Strategy
            .Select(channel => values.GetValueOrDefault(channel) ?? Default(channel))
            .ToArray();
    }

    public async Task<ChannelStrategyModel> SaveChannelAsync(
        ChannelType channel,
        ChannelStrategyModel input,
        CancellationToken ct)
    {
        Require(ChannelConstants.Strategy.Contains(channel) && input.Channel == channel, "Choose a supported channel.");
        Require(input.Revision >= 0 && input.WeeklyTarget is >= 0 and <= 100 && input.ReviewEveryDays is >= 1 and <= 90,
            "Weekly target must be 0–100 and review interval 1–90 days.");
        Require(
            input.Audience is { Length: <= 500 }
                && input.Purpose is { Length: <= 500 }
                && input.Formats is { Length: <= 500 }
            && input.Pillars is { Length: <= 500 }
                && input.Owner is { Length: <= 120 }
                && input.ProfileUrl is { Length: <= 500 },
            "Keep channel fields within their displayed limits.");
        if (!string.IsNullOrWhiteSpace(input.ProfileUrl)) ValidateUrl(input.ProfileUrl);
        var key = "channel:" + channel.ToText();
        var raw = await records.ReadAsync(key, ct);
        var current = raw is null ? Default(channel) : MarketingJson.Read<ChannelStrategyModel>(raw);
        if (current.Revision != input.Revision)
            throw new AppException(
                MarketingErrors.Conflict(
                    ConflictReasonConstants.StaleRevision,
                    "This channel changed. Reload its saved version; your edits remain in the form."));
        var saved = input with
        {
            Revision = current.Revision + 1,
            Audience = input.Audience.Trim(),
            Purpose = input.Purpose.Trim(),
            Formats = input.Formats.Trim(),
            Pillars = input.Pillars.Trim(),
            Owner = input.Owner.Trim(),
            ProfileUrl = input.ProfileUrl.Trim(),
            UpdatedAt = time.GetUtcNow() };
        if (!await records.CompareExchangeAsync(key, raw, MarketingJson.Write(saved), ct))
            throw new AppException(MarketingErrors.Conflict(
                ConflictReasonConstants.StaleRevision,
                "This channel changed. Reload before saving."));
        return saved;
    }

    /// <summary>Lists the last recorded observations, last observed first.</summary>
    public Task<IReadOnlyList<EngagementObservationModel>> ObservationsAsync(CancellationToken ct) =>
        records.GetLatestObservationsAsync(OverviewConstants.MaximumObservations, ct);

    public async Task<EngagementObservationModel> RecordAsync(EngagementInput input, string actor, CancellationToken ct)
    {
        Require(Guid.TryParseExact(input.Id, "D", out _), "Provide the observation's unique identifier.");
        Require(ChannelConstants.Strategy.Contains(input.Channel), "Choose a supported channel.");
        Require(
            input.Title is { Length: > 0 and <= 160 } && !string.IsNullOrWhiteSpace(input.Title),
            "A post title is required (160 characters maximum).");
        Require(
            input.EvidenceNote is { Length: > 0 and <= 1000 } && !string.IsNullOrWhiteSpace(input.EvidenceNote),
            "Describe the source of these manual counts (1000 characters maximum).");
        ValidateUrl(input.PostUrl);
        var now = time.GetUtcNow();
        Require(
            input.PublishedAt.Year >= 2000
                && input.ObservedAt >= input.PublishedAt
                && input.ObservedAt <= now.AddMinutes(2),
            "Observation time must follow publication and cannot be in the future.");
        long?[] values = [
            input.Views,
            input.Reach,
            input.Likes,
            input.Comments,
            input.Shares,
            input.Saves,
            input.Clicks,
            input.Enquiries,
            input.Orders];
        Require(values.Any(x => x.HasValue) && values.All(x => x is null or >= 0 and <= 1_000_000_000),
            "Enter at least one count from 0 to 1,000,000,000. Leave unavailable counts blank.");
        if (!string.IsNullOrEmpty(input.ScheduleId))
        {
            var schedule = await delivery.FindScheduleAsync(input.ScheduleId, ct);
            Require(
                schedule is not null && schedule.Channel == input.Channel,
                "The selected schedule must belong to this channel.");
        }
        var normalized = input with
        {
            Id = Guid.Parse(input.Id).ToString("D"),
            Title = input.Title.Trim(),
            PostUrl = input.PostUrl.Trim(),
            EvidenceNote = input.EvidenceNote.Trim(),
            ScheduleId = string.IsNullOrWhiteSpace(input.ScheduleId) ? null : input.ScheduleId,
            PublishedAt = input.PublishedAt.ToUniversalTime(),
            ObservedAt = input.ObservedAt.ToUniversalTime() };
        var key = "engagement:" + normalized.Id;
        var saved = new EngagementObservationModel(normalized, now, actor);
        if (await records.CompareExchangeAsync(key, null, MarketingJson.Write(saved), ct)) return saved;
        var previous = MarketingJson.Read<EngagementObservationModel>((await records.ReadAsync(key, ct))!);
        if (previous.Observation != normalized)
            throw new AppException(
                MarketingErrors.Conflict(
                    ConflictReasonConstants.OperationReused,
                    "That observation identifier already records different values. Create a new observation."));
        return previous;
    }

    public async Task<OperationsOverviewModel> OverviewAsync(CancellationToken ct)
    {
        var now = time.GetUtcNow();
        var start = TashkentCalendar.WeekStartOf(now);
        var end = start.AddDays(7);
        var strategies = await ChannelsAsync(ct);
        var settings = await automation.GetAsync(ct);
        var counts = await records.CountPostingAsync(now, start, end, ct);
        var countsOf = counts.Channels.ToDictionary(x => x.Channel);
        var summaries = strategies
            .Select(strategy => Summarize(
                strategy,
                countsOf.GetValueOrDefault(strategy.Channel) ?? new ChannelCountsModel { Channel = strategy.Channel },
                CountSlots(settings, strategy.Channel),
                now))
            .ToArray();
        var overdue = await posts.GetOverdueSchedulesAsync(now, OverviewConstants.MaximumAttention, ct);
        var attention = await records.GetAttentionDeliveriesAsync(
            now - LateDelivery,
            OverviewConstants.MaximumAttention,
            ct);
        var metrics = await records.GetMetricsAsync(OverviewConstants.MaximumMetricPlans, 0, ct);
        return new OperationsOverviewModel(
            now,
            start,
            end,
            TashkentCalendar.ZoneId,
            summaries,
            workers.Read(),
            await runner.StatusAsync(ct),
            policy.Settings,
            counts.ApprovedUnplanned,
            counts.Queued,
            counts.Running,
            counts.Failed,
            counts.Unknown,
            counts.Held,
            [.. overdue],
            [.. attention],
            [.. await ObservationsAsync(ct)],
            metrics.SelectMany(x => x.Observations).ToArray(),
            counts.Observations);
    }

    private static int CountSlots(AutomationSettingsModel settings, ChannelType channel) =>
        settings.Slots
            .Where(x => x.Channel == channel && x.Enabled)
            .SelectMany(x => x.Days.Select(day => (day, x.Time)))
            .Distinct()
            .Count();

    /// <summary>Joins a channel's strategy with its counts, and warns where they fall short of it.</summary>
    private static ChannelSummaryModel Summarize(
        ChannelStrategyModel strategy,
        ChannelCountsModel counts,
        int slots,
        DateTimeOffset now)
    {
        var warnings = new List<string>();
        if (strategy.Active && strategy.WeeklyTarget > 0 && slots < strategy.WeeklyTarget
            && ChannelConstants.Slot.Contains(strategy.Channel))
            warnings.Add("Weekly slot count is below the channel target.");
        if (strategy.Active && (counts.LastObservedAt is null
            || now - counts.LastObservedAt > TimeSpan.FromDays(strategy.ReviewEveryDays)))
            warnings.Add("Engagement review is due; missing observations are not zero results.");
        if (strategy.Active && string.IsNullOrWhiteSpace(strategy.Owner))
            warnings.Add("Choose who owns this channel.");
        if (counts.DuePlans > 0)
            warnings.Add("A planned post is overdue and has not been authorized for delivery.");
        return new ChannelSummaryModel(
            strategy,
            slots,
            counts.UpcomingPlans,
            counts.ConfirmedReceipts,
            counts.ManualPosts,
            counts.DuePlans,
            counts.LastObservedAt,
            [.. warnings]);
    }

    private static ChannelStrategyModel Default(ChannelType channel) =>
        new(channel, 0, false, "", "", "", "", "", "", 0, 7, null);
    private static void Require(bool valid, string message)
    {
        if (!valid) throw new AppException(MarketingErrors.Invalid(message));
    }
    private static void ValidateUrl(string? url) =>
        Require(url is { Length: > 0 and <= 500 } && Uri.TryCreate(url, UriKind.Absolute, out var uri)
        && uri.Scheme == "https" && uri.UserInfo.Length == 0 && !string.IsNullOrWhiteSpace(uri.Host),
        "Use an HTTPS page URL without credentials (500 characters maximum).");
}
