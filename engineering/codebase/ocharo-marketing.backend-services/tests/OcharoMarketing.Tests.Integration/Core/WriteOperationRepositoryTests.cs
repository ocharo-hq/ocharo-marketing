using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Time.Testing;
using OcharoMarketing.Application.Core.Constants;
using OcharoMarketing.Application.Core.Errors;
using OcharoMarketing.Application.Core.Models;
using OcharoMarketing.Domain.Core.Entities;
using OcharoMarketing.Domain.Core.Enums;
using OcharoMarketing.Persistence;
using OcharoMarketing.Persistence.Core.Repositories;
using OcharoMarketing.Tests.Support;
using OcharoMarketing.Tests.Support.Core;
using WoD.Sdk.Beta.Be.Foundation.Errors;
using Xunit;

namespace OcharoMarketing.Tests.Integration.Core;

/// <summary>Covers a write a client sends again: on another host, meanwhile, and after a stop.</summary>
public sealed class WriteOperationRepositoryTests : IAsyncLifetime
{
    private readonly MarketingDatabase database = new();
    private readonly FakeTimeProvider clock = new(new(2026, 12, 23, 9, 0, 0, TimeSpan.Zero));
    private readonly WriteOperationModel operation = WriteOperations.New();
    private int calls;

    public Task InitializeAsync() => database.InitializeAsync();

    public Task DisposeAsync() => database.DisposeAsync();

    [Fact]
    public async Task Run_ShouldWriteOnce_WhenTwoHostsGetTheSameRequestAtOnce()
    {
        await using var first = database.NewContext();
        await using var second = database.NewContext();
        var isWritten = new TaskCompletionSource();
        var maySave = new TaskCompletionSource();
        var one = RunAsync(first, "input", async () =>
        {
            isWritten.SetResult();
            await maySave.Task;
        });
        await isWritten.Task;
        var two = RunAsync(second, "input");
        await Task.Delay(TimeSpan.FromMilliseconds(300));
        two.IsCompleted.Should().BeFalse("the repeat waits for the first request");
        maySave.SetResult();

        (await two).Should().Be(await one);

        (await RowsAsync()).Should().Equal("row-1");
    }

    [Fact]
    public async Task Run_ShouldSayTheFirstStillRuns_WhenItTakesLongerThanARepeatWaits()
    {
        await using var first = database.NewContext();
        await using var second = database.NewContext();
        var isWritten = new TaskCompletionSource();
        var maySave = new TaskCompletionSource();
        var one = RunAsync(first, "input", async () =>
        {
            isWritten.SetResult();
            await maySave.Task;
        });
        await isWritten.Task;

        await RefusedAsync(() => RunAsync(second, "input"), ConflictReasonConstants.OperationRunning);
        maySave.SetResult();
        await one;

        (await RunAsync(second, "input")).Should().Be("row-1");
    }

    [Fact]
    public async Task Run_ShouldRefuseTheId_WhenItNamesOtherInputOrAnotherWrite()
    {
        await using var db = database.NewContext();
        await RunAsync(db, "input");
        var operations = new WriteOperationRepository(db, clock);

        await RefusedAsync(() => RunAsync(db, "other input"), ConflictReasonConstants.OperationReused);
        await RefusedAsync(
            () => operations.RunAsync(operation, WriteOperationType.SlotFill, "input", _ => WriteAsync(db), default),
            ConflictReasonConstants.OperationReused);

        (await RowsAsync()).Should().Equal("row-1");
    }

    [Fact]
    public async Task Run_ShouldWriteForEachOrganization_WhenBothUseTheSameId()
    {
        await using var db = database.NewContext();
        var other = operation with { OrganizationId = Guid.NewGuid() };

        var ours = await RunAsync(db, "input");
        var theirs = await new WriteOperationRepository(db, clock).RunAsync(
            other, WriteOperationType.DraftCreate, "other input", _ => WriteAsync(db), default);

        (ours, theirs).Should().Be(("row-1", "row-2"));
        (await RunAsync(db, "input")).Should().Be("row-1");
    }

    [Fact]
    public async Task Run_ShouldLeaveNothing_WhenTheWriteFails_AndRunTheSameRequestAgain()
    {
        await using var db = database.NewContext();

        await FluentActions
            .Awaiting(() => RunAsync(db, "input", () => throw new AppException(MarketingErrors.Invalid("No."))))
            .Should().ThrowExactlyAsync<AppException>();
        (await RowsAsync()).Should().BeEmpty();
        db.ChangeTracker.Clear();

        (await RunAsync(db, "input")).Should().Be("row-2");
        (await RowsAsync()).Should().Equal("row-2");
    }

    [Fact]
    public async Task RunPaid_ShouldKeepTheAnswer_WhenTheClientLeavesDuringTheCall()
    {
        using var client = new CancellationTokenSource();
        await using var first = database.NewContext();
        await using var second = database.NewContext();

        await PayAsync(first, async ct =>
        {
            await client.CancelAsync();
            ct.ThrowIfCancellationRequested();
        }, client.Token);

        (await PayAsync(second)).Should().Be("answer-1");
        calls.Should().Be(1);
    }

    [Fact]
    public async Task RunPaid_ShouldRefuseARepeatAtOnce_WhileTheFirstCallRuns()
    {
        await using var first = database.NewContext();
        await using var second = database.NewContext();
        var isCalling = new TaskCompletionSource();
        var mayAnswer = new TaskCompletionSource();
        var one = PayAsync(first, async _ =>
        {
            isCalling.SetResult();
            await mayAnswer.Task;
        });
        await isCalling.Task;

        await RefusedAsync(() => PayAsync(second), ConflictReasonConstants.OperationRunning);
        mayAnswer.SetResult();
        var paid = await one;

        (await PayAsync(second)).Should().Be(paid);
        calls.Should().Be(1);
    }

    [Fact]
    public async Task RunPaid_ShouldNeverCallAgain_WhenTheHostStoppedBeforeTheAnswerWasSaved()
    {
        var isStopped = new TaskCompletionSource();
        var never = new TaskCompletionSource();
        await using var stopping = database.NewContext(new BeforeCommandInterceptor(
            "UPDATE marketing.write_operations",
            () =>
            {
                isStopped.SetResult();
                return never.Task;
            }));
        await using var restarted = database.NewContext();
        _ = PayAsync(stopping);
        await isStopped.Task;

        await RefusedAsync(() => PayAsync(restarted), ConflictReasonConstants.OperationRunning);
        clock.Advance(TimeSpan.FromMinutes(11));
        await RefusedAsync(() => PayAsync(restarted), ConflictReasonConstants.OperationUnknown);

        calls.Should().Be(1);
    }

    [Fact]
    public async Task RunPaid_ShouldAnswerWhatWasPaidFor_WhenItCannotBeStored()
    {
        await using var db = database.NewContext(new BeforeCommandInterceptor(
            "UPDATE marketing.write_operations", () => throw new IOException("The connection broke.")));

        (await PayAsync(db)).Should().Be("answer-1");

        await RefusedAsync(() => PayAsync(db), ConflictReasonConstants.OperationUnknown);
        calls.Should().Be(1);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task RunPaid_ShouldNeverCallAgain_WhenTheOutcomeIsUnknown(bool isTold)
    {
        await using var db = database.NewContext();
        Exception lost = isTold ? new AppException(MarketingErrors.OutcomeUnknown("Lost.")) : new IOException("Lost.");

        await FluentActions.Awaiting(() => PayAsync(db, _ => throw lost)).Should().ThrowAsync<Exception>();

        await RefusedAsync(() => PayAsync(db), ConflictReasonConstants.OperationUnknown);
        calls.Should().Be(1);
    }

    [Fact]
    public async Task RunPaid_ShouldCallAgain_WhenTheProviderTookNothing()
    {
        await using var db = database.NewContext();
        await FluentActions
            .Awaiting(() => PayAsync(db, _ => throw new AppException(MarketingErrors.Refused("Busy."))))
            .Should().ThrowExactlyAsync<AppException>();

        (await PayAsync(db)).Should().Be("answer-2");
    }

    private Task<string> RunAsync(OcharoMarketingDbContext db, string input, Func<Task>? then = null) =>
        new WriteOperationRepository(db, clock).RunAsync(
            operation,
            WriteOperationType.DraftCreate,
            input,
            async _ =>
            {
                var row = await WriteAsync(db);
                if (then is not null) await then();
                return row;
            },
            default);

    private Task<string> PayAsync(
        OcharoMarketingDbContext db,
        Func<CancellationToken, Task>? during = null,
        CancellationToken ct = default) =>
        new WriteOperationRepository(db, clock).RunPaidAsync(
            operation,
            WriteOperationType.TextAssist,
            "input",
            async token =>
            {
                var call = Interlocked.Increment(ref calls);
                if (during is not null) await during(token);
                return $"answer-{call}";
            },
            ct);

    /// <summary>Writes one row, named by how many were tried before it.</summary>
    private async Task<string> WriteAsync(OcharoMarketingDbContext db)
    {
        var id = $"row-{Interlocked.Increment(ref calls)}";
        db.Metadata.Add(new MetadataRecord { Id = id, Json = "{}" });
        await db.SaveChangesAsync();
        return id;
    }

    private async Task<string[]> RowsAsync()
    {
        await using var db = database.NewContext();
        return await db.Metadata.Where(x => x.Id.StartsWith("row-")).Select(x => x.Id).Order().ToArrayAsync();
    }

    private static async Task RefusedAsync(Func<Task> act, string reason)
    {
        var refused = await FluentActions.Awaiting(act).Should().ThrowExactlyAsync<AppException>();
        ErrorStatus.Of(refused.Which).Should().Be(409);
        refused.Which.Error.Metadata![MarketingErrors.ReasonKey].Should().Be(reason);
    }
}
