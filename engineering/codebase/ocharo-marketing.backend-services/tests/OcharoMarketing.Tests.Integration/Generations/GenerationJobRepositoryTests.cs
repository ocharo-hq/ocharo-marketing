using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using OcharoMarketing.Application.Generations;
using OcharoMarketing.Application.Generations.Enums;
using OcharoMarketing.Application.Generations.Models;
using OcharoMarketing.Application.Providers;
using OcharoMarketing.Domain.Generations.Enums;
using OcharoMarketing.Persistence.Core.Repositories;
using OcharoMarketing.Persistence;
using OcharoMarketing.Persistence.Generations.Repositories;
using OcharoMarketing.Tests.Support;
using OcharoMarketing.Tests.Support.Core;
using WoD.Sdk.Beta.Be.Foundation.Errors;
using Xunit;

namespace OcharoMarketing.Tests.Integration.Generations;

/// <summary>Claims, releases and recovery of generation jobs across real PostgreSQL contexts.</summary>
public sealed class GenerationJobRepositoryTests : IAsyncLifetime
{
    private static readonly TimeSpan Lease = TimeSpan.FromMinutes(1);
    private readonly MarketingDatabase database = new();
    private readonly DateTimeOffset now = new(2026, 12, 23, 9, 0, 0, TimeSpan.Zero);

    public Task InitializeAsync() => database.InitializeAsync();

    public Task DisposeAsync() => database.DisposeAsync();

    [Fact]
    public async Task Claim_ShouldSurviveContextsAndClaimOnlyOnce()
    {
        await EnqueueAsync("card-job", GenerationJobType.Card);
        await using var first = database.NewContext();
        await using var second = database.NewContext();

        var claim = await Claim(first, GenerationJobType.Card, now);

        claim.Should().NotBeNull();
        (await Claim(second, GenerationJobType.Card, now)).Should().BeNull();
        await new GenerationJobRepository(first).CompleteAsync(claim, ["output"], default);
        (await JobAsync()).Status.Should().Be(GenerationJobStatus.Completed);
    }

    [Theory]
    [InlineData("""{"provider":"openai","prompt":"x","referenceAssetIds":["front","back"],"model":"m-1"}""", 2, "m-1")]
    [InlineData("""{"provider":"openai","prompt":"x","referenceAssetIds":[]}""", 0, null)]
    [InlineData("""{"provider":"openai","prompt":"x","referenceAssetIds":null}""", 0, null)]
    public async Task GetJobs_ShouldNameTheReferencesAndModel_OfAJobAnEarlierReleaseQueued(
        string payload,
        int references,
        string? model)
    {
        await EnqueueAsync("paid", GenerationJobType.Image, payload: payload);
        await using var db = database.NewContext();
        // An earlier release's document holds neither field.
        await db.Database.ExecuteSqlRawAsync(
            "UPDATE marketing.generation_jobs SET json = json - 'referenceAssetIds' - 'model'");

        var job = await JobAsync();

        job.ReferenceAssetIds.Should().Equal(new[] { "front", "back" }.Take(references));
        job.Model.Should().Be(model);
    }

    [Fact]
    public async Task GetJobs_ShouldLeaveACardsPayloadUnread()
    {
        await EnqueueAsync("card", GenerationJobType.Card, payload: """{"html":"<html></html>","model":"m-1"}""");

        var job = await JobAsync();

        job.ReferenceAssetIds.Should().BeEmpty();
        job.Model.Should().BeNull();
    }

    [Fact]
    public async Task Claim_ShouldTakeOnlyItsOwnKind()
    {
        await EnqueueAsync("paid", GenerationJobType.Image);
        await using var db = database.NewContext();

        (await Claim(db, GenerationJobType.Card, now)).Should().BeNull();

        (await Claim(db, GenerationJobType.Image, now))!.Id.Should().Be("paid");
    }

    [Fact]
    public async Task Claim_ShouldReadNoPayloadButItsOwn()
    {
        await EnqueueAsync("expired", GenerationJobType.Card, now.AddMinutes(-2));
        await EnqueueAsync("next", GenerationJobType.Card, now.AddMinutes(-1));
        await EnqueueAsync("later", GenerationJobType.Card, now);
        await using (var earlier = database.NewContext())
        {
            for (var attempt = 0; attempt < GenerationRecoveryRules.MaximumInterruptedAttempts; attempt++)
                (await Claim(earlier, GenerationJobType.Card, now.AddHours(attempt - 9)))!.Id.Should().Be("expired");
        }
        var commands = new List<string>();
        await using var db = new OcharoMarketingDbContext(new DbContextOptionsBuilder<OcharoMarketingDbContext>()
            .UseNpgsql(database.ConnectionString)
            .UseSnakeCaseNamingConvention()
            .EnableSensitiveDataLogging()
            .LogTo(commands.Add, [Microsoft.EntityFrameworkCore.Diagnostics.RelationalEventId.CommandExecuting])
            .Options);

        var claim = await Claim(db, GenerationJobType.Card, now);

        claim!.Id.Should().Be("next");
        claim.PayloadJson.Should().Contain("next");
        commands.Should().ContainSingle(x => x.Contains("payload_json")).Which.Should().Contain("'next'");
        (await JobAsync("expired")).Status.Should().Be(GenerationJobStatus.Failed);
    }

    [Fact]
    public async Task Claim_ShouldMoveAnExpiredCardOn_AndRefuseItsEarlierWorker()
    {
        await EnqueueAsync("local", GenerationJobType.Card);
        await using var db = database.NewContext();
        var lost = await Claim(db, GenerationJobType.Card, now);

        var recovered = await Claim(db, GenerationJobType.Card, now.AddMinutes(2));

        recovered!.Id.Should().Be("local");
        recovered.ClaimToken.Should().NotBe(lost!.ClaimToken);
        await FluentActions
            .Awaiting(() => new GenerationJobRepository(db).CompleteAsync(lost, ["stale-output"], default))
            .Should()
            .ThrowExactlyAsync<AppException>();
    }

    [Fact]
    public async Task Claim_ShouldRunAnExpiredPaidJobAgain_WhenNothingWasSent()
    {
        await EnqueueAsync("paid", GenerationJobType.Image);
        await using var db = database.NewContext();
        await Claim(db, GenerationJobType.Image, now);

        var again = await Claim(db, GenerationJobType.Image, now.AddMinutes(2));

        again!.Id.Should().Be("paid");
        again.Attempt.Should().Be(2);
        again.Checkpoint!.Progress.Should().Be(GenerationProgressStatus.Claimed);
    }

    [Fact]
    public async Task Claim_ShouldMarkAnExpiredPaidJobUnknown_WhenItsCallMayHaveBeenMade()
    {
        await EnqueueAsync("paid", GenerationJobType.Image);
        await using var db = database.NewContext();
        var claim = await Claim(db, GenerationJobType.Image, now);
        await new GenerationJobRepository(db).CheckpointAsync(
            claim!,
            new(GenerationProgressStatus.Dispatched, new ProviderReceipt("gemini", "interaction", "i-1")),
            now,
            default);

        (await Claim(db, GenerationJobType.Image, now.AddMinutes(2))).Should().BeNull();

        var job = await JobAsync();
        job.Status.Should().Be(GenerationJobStatus.Unknown);
        job.Message.Should().Contain("after the request was sent");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("""{"provider":"gemini","stage":"interaction","externalId":"i-1"}""")]
    public async Task Claim_ShouldMarkAnExpiredPaidJobUnknown_WhenAnEarlierReleaseRanIt(string? checkpoint)
    {
        await EnqueueAsync("paid", GenerationJobType.Image);
        await using var db = database.NewContext();
        await Claim(db, GenerationJobType.Image, now);
        await db.GenerationJobs.ExecuteUpdateAsync(x => x.SetProperty(row => row.CheckpointJson, checkpoint));

        (await Claim(db, GenerationJobType.Image, now.AddMinutes(2))).Should().BeNull();

        (await JobAsync()).Status.Should().Be(GenerationJobStatus.Unknown);
    }

    [Fact]
    public async Task Claim_ShouldKeepTheImagesOfAnExpiredPaidJob()
    {
        await EnqueueAsync("paid", GenerationJobType.Image);
        await using var db = database.NewContext();
        var claim = await Claim(db, GenerationJobType.Image, now);
        await new GenerationJobRepository(db).CheckpointAsync(claim!, Generated, now, default);

        var again = await Claim(db, GenerationJobType.Image, now.AddMinutes(2));

        again!.Checkpoint.Should().BeEquivalentTo(Generated);
    }

    [Fact]
    public async Task Checkpoint_ShouldRefuseTheStepBeforeAPaidCall_WhenTheLeaseIsOver()
    {
        await EnqueueAsync("paid", GenerationJobType.Image);
        await using var db = database.NewContext();
        var claim = await Claim(db, GenerationJobType.Image, now);
        var repository = new GenerationJobRepository(db);
        var late = now.Add(Lease);

        await FluentActions
            .Awaiting(() => repository.CheckpointAsync(claim!, new(GenerationProgressStatus.Dispatched), late, default))
            .Should().ThrowExactlyAsync<AppException>();

        (await repository.FindProgressAsync(claim!, default)).Should().Be(GenerationProgressStatus.Claimed);
        // What a paid call brought back is never turned away for being late.
        await repository.CheckpointAsync(claim!, Generated, late, default);
        (await repository.FindProgressAsync(claim!, default)).Should().Be(GenerationProgressStatus.Generated);
    }

    [Fact]
    public async Task Claim_ShouldNotRunAPaidJobAgain_WhenASlowerClockJustDispatchedIt()
    {
        await EnqueueAsync("paid", GenerationJobType.Image);
        await using var slower = database.NewContext();
        var claim = await Claim(slower, GenerationJobType.Image, now);
        await using var faster = database.NewContext(new BeforeCommandInterceptor(
            "UPDATE marketing.generation_jobs",
            () => new GenerationJobRepository(slower)
                .CheckpointAsync(claim!, new(GenerationProgressStatus.Dispatched), now, default)));

        (await Claim(faster, GenerationJobType.Image, now.AddMinutes(2))).Should().BeNull();
        (await Claim(faster, GenerationJobType.Image, now.AddMinutes(3))).Should().BeNull();

        (await JobAsync()).Status.Should().Be(GenerationJobStatus.Unknown);
    }

    [Fact]
    public async Task RetryLater_ShouldHoldTheJobUntilItIsDue()
    {
        await EnqueueAsync("paid", GenerationJobType.Image);
        await using var db = database.NewContext();
        var claim = await Claim(db, GenerationJobType.Image, now);
        var repository = new GenerationJobRepository(db);
        await repository.CheckpointAsync(claim!, Generated, now, default);

        await repository.RetryLaterAsync(claim!, "Waiting.", now.AddMinutes(5), default);

        (await JobAsync()).Should().Match<GenerationJobModel>(
            x => x.Status == GenerationJobStatus.Queued && x.Message == "Waiting.");
        (await Claim(db, GenerationJobType.Image, now.AddMinutes(4))).Should().BeNull();
        var again = await Claim(db, GenerationJobType.Image, now.AddMinutes(5));
        again!.Checkpoint!.Progress.Should().Be(GenerationProgressStatus.Generated);
    }

    [Theory]
    [InlineData(GenerationJobType.Card, null, GenerationJobStatus.Queued)]
    [InlineData(GenerationJobType.Image, GenerationProgressStatus.Claimed, GenerationJobStatus.Queued)]
    [InlineData(GenerationJobType.Image, GenerationProgressStatus.Generated, GenerationJobStatus.Queued)]
    [InlineData(GenerationJobType.Image, GenerationProgressStatus.Dispatched, GenerationJobStatus.Unknown)]
    public async Task Release_ShouldQueueTheJobAtOnce_UnlessItsCallMayHaveBeenMade(
        GenerationJobType kind,
        GenerationProgressStatus? progress,
        GenerationJobStatus expected)
    {
        await EnqueueAsync("job", kind);
        await using var db = database.NewContext();
        var repository = new GenerationJobRepository(db);
        var claim = await Claim(db, kind, now);
        if (progress is not null)
            await repository.CheckpointAsync(claim!, new(progress), now, default);

        await repository.ReleaseAsync(claim!, default);

        (await JobAsync()).Status.Should().Be(expected);
        var again = await Claim(db, kind, now);
        (again is not null).Should().Be(expected == GenerationJobStatus.Queued);
    }

    private static GenerationCheckpointModel Generated { get; } = new(
        GenerationProgressStatus.Generated,
        new ProviderReceipt("gemini", "interaction", "i-1"),
        "model-1",
        [new KeptImageModel("generated/paid/1.png", "image/png")]);

    private static Task<JobClaim?> Claim(OcharoMarketingDbContext db, GenerationJobType kind, DateTimeOffset at) =>
        new GenerationJobRepository(db).ClaimAsync(kind, at, Lease, default);

    private async Task EnqueueAsync(
        string id,
        GenerationJobType kind,
        DateTimeOffset? createdAt = null,
        string? payload = null)
    {
        await using var db = database.NewContext();
        var job = new GenerationJobModel(
            id,
            kind,
            kind == GenerationJobType.Card ? "local" : "openai",
            "Test",
            null,
            GenerationJobStatus.Queued,
            createdAt ?? now,
            [],
            null);
        await new GenerationJobRepository(db).EnqueueAsync(
            job,
            payload ?? $$"""{"payload":"{{id}}"}""",
            null,
            default);
    }

    private async Task<GenerationJobModel> JobAsync(string? id = null)
    {
        await using var db = database.NewContext();
        var jobs = await new MarketingRepository(db).GetLatestJobsAsync(100, default);
        return jobs.Should().ContainSingle(x => id == null || x.Id == id).Which;
    }
}
