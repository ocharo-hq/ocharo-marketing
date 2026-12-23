using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using OcharoMarketing.Application.Assets.Models;
using OcharoMarketing.Application.Assets.Services;
using OcharoMarketing.Application.Deliveries.Commands;
using OcharoMarketing.Application.Deliveries.Models;
using OcharoMarketing.Application.Generations.Models;
using OcharoMarketing.Application.Generations.Services;
using OcharoMarketing.Application.Posts.Models;
using OcharoMarketing.Application.Providers;
using OcharoMarketing.Domain.Core.Enums;
using OcharoMarketing.Domain.Core.Extensions;
using OcharoMarketing.Domain.Posts.Enums;
using OcharoMarketing.Infrastructure.Deliveries.CommandHandlers;
using OcharoMarketing.Infrastructure.Deliveries.Services;
using OcharoMarketing.Infrastructure.Deliveries.Settings;
using OcharoMarketing.Infrastructure.Providers;
using OcharoMarketing.Persistence;
using OcharoMarketing.Persistence.Deliveries.Repositories;
using OcharoMarketing.Persistence.Posts.Repositories;
using OcharoMarketing.Persistence.Products.Repositories;
using OcharoMarketing.Tests.Support;
using WoD.Sdk.Beta.Be.Mediator.Result;
using Xunit;

namespace OcharoMarketing.Tests.Integration.Deliveries;

/// <summary>A delivery setup over its own database, with the clock, settings, providers and files scripted.</summary>
internal sealed class DeliveryHarness : IAsyncLifetime
{
    /// <summary>The Telegram connection's settings.</summary>
    public TelegramProviderOptions TelegramOptions { get; } = new()
    {
        Enabled = true,
        BotToken = "fake-local-only",
        BotId = "123",
        DestinationChatId = "-1001",
    };

    /// <summary>The X connection's settings.</summary>
    public XProviderOptions XOptions { get; } = new()
    {
        Enabled = true,
        EnableMetricReads = true,
        AccessToken = "fake-local-only",
        UserId = "456",
    };

    public MarketingDatabase Database { get; } = new();
    public FakeTimeProvider Clock { get; } = new(DateTimeOffset.UtcNow);
    public FixedMonitor<PublicationSettings> Publication { get; } = new(new PublicationSettings());
    public ScriptedAssets Assets { get; } = new();

    /// <summary>Gets or sets the image service a test puts in place of the scripted images.</summary>
    public Func<OcharoMarketingDbContext, IAssetService>? RealAssets { get; set; }

    public ScriptedPublisher Telegram { get; } = new("telegram");
    public ScriptedPublisher X { get; } = new("x");
    public ScriptedVerifier TelegramVerifier { get; } = new("telegram", "123", "-1001") { Username = "ocharo_test" };
    public ScriptedVerifier XVerifier { get; } = new("x", "456", "456") { Username = "ocharo" };

    public IConfigurationRoot Configuration { get; } = new ConfigurationBuilder().AddInMemoryCollection(
        new Dictionary<string, string?>
        {
            ["Marketing:EnableLivePublishing"] = "true",
            ["Marketing:EnableAccountVerification"] = "true",
            ["Marketing:EnableMetricReads"] = "true",
            ["Providers:Telegram:Enabled"] = "true",
            ["Providers:X:Enabled"] = "true",
            ["Providers:X:EnableMetricReads"] = "true",
        }).Build();

    public Task InitializeAsync() => Database.InitializeAsync();

    public Task DisposeAsync() => Database.DisposeAsync();

    public static DeliveryRepository Deliveries(OcharoMarketingDbContext db) => new(db, new PostRepository(db));

    /// <summary>The service over a context; a given broker replaces its provider's scripted one.</summary>
    public PublicationService Service(OcharoMarketingDbContext db, params ISocialPublishingBroker[] brokers) =>
        new(
            Deliveries(db),
            new PostRepository(db),
            new ProductRepository(db),
            RealAssets?.Invoke(db) ?? Assets,
            new Connections(),
            TestDeliveryPolicy.Create(Configuration, TelegramOptions, XOptions),
            Publication,
            [TelegramVerifier, XVerifier],
            [.. brokers.Append(Telegram).Append(X).DistinctBy(broker => broker.Provider)],
            Clock,
            NullLogger<PublicationService>.Instance);

    public async Task<AppResult<PublicationOperationModel>> ConfirmAsync(
        OcharoMarketingDbContext db,
        string scheduleId,
        ConfirmPublicationInput input,
        string? operatorId = "operator-sub") =>
        await new PublicationConfirmCommandHandler(Deliveries(db), Clock).HandleAsync(
            new PublicationConfirmCommand { ScheduleId = scheduleId, Input = input, ConfirmedBy = operatorId },
            default);

    /// <summary>Plans an approved post one minute ahead.</summary>
    public async Task<ScheduleModel> PlanAsync(
        OcharoMarketingDbContext db,
        ChannelType channel = ChannelType.Telegram,
        string caption = "Reviewed product caption",
        bool photo = true)
    {
        var id = Guid.NewGuid().ToString("N");
        var posts = new PostRepository(db);
        var draft = new DraftModel(
            id,
            "Reviewed vest",
            "nimcha",
            "t02-bone",
            LocaleType.En,
            caption,
            [channel],
            photo ? ["front"] : [],
            1,
            null,
            DraftStatus.Draft,
            Clock.GetUtcNow(),
            Clock.GetUtcNow());
        await posts.SaveDraftAsync(draft, null, default);
        await posts.ApproveDraftAsync(id, 1, default);
        return await posts.ScheduleAsync(
            new(
                Guid.NewGuid().ToString("N"),
                id,
                1,
                channel,
                Clock.GetUtcNow().AddMinutes(1),
                ScheduleStatus.Planned,
                "Manual plan",
                null,
                draft.Title),
            default);
    }

    /// <summary>Queues a plan as an operator does, verifying its account first when nobody has.</summary>
    public async Task<PublicationOperationModel> QueueAsync(OcharoMarketingDbContext db, ScheduleModel plan)
    {
        var connection = plan.Channel.ToText();
        if (await Deliveries(db).FindConnectionAsync(connection, default) is null)
            await Service(db).VerifyAsync(connection, default);
        db.ChangeTracker.Clear();
        var revision = (await Deliveries(db).FindConnectionAsync(connection, default))!.Revision;
        return await Service(db).QueueAsync(
            plan.Id,
            new(1, connection, revision, Guid.NewGuid().ToString(), plan.ScheduledAt),
            default);
    }

    /// <summary>Plans, queues and lets the slot come.</summary>
    public async Task<ScheduleModel> DueAsync(OcharoMarketingDbContext db, ChannelType channel = ChannelType.Telegram)
    {
        var plan = await PlanAsync(db, channel);
        await QueueAsync(db, plan);
        Clock.Advance(TimeSpan.FromMinutes(2));
        return plan;
    }

    public async Task<PublicationOperationModel> OperationAsync(string scheduleId)
    {
        await using var db = Database.NewContext();
        return (await Deliveries(db).FindOperationAsync(scheduleId, default))!;
    }

    public async Task<ScheduleModel> ScheduleAsync(string scheduleId)
    {
        await using var db = Database.NewContext();
        return (await Deliveries(db).FindScheduleAsync(scheduleId, default))!;
    }

    /// <summary>Answers each publication by its script, in turn, then accepts every later one.</summary>
    public sealed class ScriptedPublisher(string provider) : ISocialPublishingBroker
    {
        public string Provider => provider;
        public IReadOnlySet<string> Capabilities { get; } = new HashSet<string> { "text", "photo" };
        public List<SocialPublishRequest> Requests { get; } = [];
        public Queue<Func<SocialPublishRequest, CancellationToken, Task<SocialPublishResult>>> Script { get; } = new();

        public void Answer(BrokerOutcome outcome, string message, TimeSpan? retryAfter = null) =>
            Script.Enqueue((_, _) => Task.FromResult(
                new SocialPublishResult(outcome, provider, "scripted", message, null, retryAfter)));

        public async Task<SocialPublishResult> PublishAsync(SocialPublishRequest request, CancellationToken ct)
        {
            Requests.Add(request);
            if (Script.TryDequeue(out var answer)) return await answer(request, ct);
            var ids = new Dictionary<string, string>
            {
                ["account_id"] = request.AccountId!,
                ["chat_id"] = request.DestinationId,
            };
            return new(
                BrokerOutcome.Succeeded,
                provider,
                "published",
                "Fake publication",
                new(provider, "published", "9001", ids));
        }
    }

    /// <summary>Verifies the configured account, or answers the outcome a test sets.</summary>
    public sealed class ScriptedVerifier(string provider, string account, string destination)
        : IProviderVerificationBroker
    {
        public string Provider => provider;
        public BrokerOutcome Outcome { get; set; } = BrokerOutcome.Succeeded;
        public string DisplayName { get; set; } = "Test account";
        public string? Username { get; set; }

        public Task<ProviderVerificationResult> VerifyAsync(ProviderVerificationRequest input, CancellationToken ct) =>
            Task.FromResult(Outcome == BrokerOutcome.Succeeded
                ? new ProviderVerificationResult(
                    Outcome,
                    provider,
                    "verified",
                    "Fake identity",
                    new(account, destination, DisplayName, ["text", "photo"], DateTimeOffset.UtcNow, Username))
                : new ProviderVerificationResult(Outcome, provider, "scripted", "Scripted verification answer."));
    }

    /// <summary>Holds one image; each queued failure is thrown by one read.</summary>
    public sealed class ScriptedAssets : IAssetService
    {
        private readonly byte[] bytes = [137, 80, 78, 71, 13, 10, 26, 10];
        private readonly AssetModel asset = new(
            "front",
            "front.png",
            "image/png",
            8,
            new string('a', 64),
            "Test source",
            "/api/marketing/assets/front",
            "front");

        public Queue<Func<CancellationToken, Task>> Script { get; } = new();

        public async Task<PrivateAssetContent> ReadAsync(string id, CancellationToken ct)
        {
            if (Script.TryDequeue(out var step)) await step(ct);
            return new(asset, bytes);
        }

        public Task<AssetContent> OpenAsync(string id, CancellationToken ct) => throw new NotSupportedException();

        public Task<AssetModel> SaveAsync(
            byte[] bytes,
            string fileName,
            string provenance,
            string role,
            CancellationToken ct,
            string? id = null) => throw new NotSupportedException();

        public Task<byte[]> ExportDraftAsync(string id, CancellationToken ct) => throw new NotSupportedException();
    }

    private sealed class Connections : IExternalMarketingService
    {
        public IReadOnlyList<ConnectionModel> GetConnections() =>
        [
            new("telegram", "Telegram", "social", "configured", [], "", ""),
            new("x", "X", "social", "configured", [], "", ""),
        ];

        public bool CanGenerate(string provider) => false;

        public Task<object> AssistAsync(string prompt, string operation, LocaleType locale, CancellationToken ct) =>
            throw new NotSupportedException();

        public Task ExecuteGenerationAsync(JobClaim claim, CancellationToken ct) => throw new NotSupportedException();
    }
}
