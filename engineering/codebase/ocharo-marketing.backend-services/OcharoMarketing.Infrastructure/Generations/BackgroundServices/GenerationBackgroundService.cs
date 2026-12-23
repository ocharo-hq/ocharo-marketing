using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using OcharoMarketing.Application.Assets.Services;
using OcharoMarketing.Application.Cards;
using OcharoMarketing.Application.Cards.Services;
using OcharoMarketing.Application.Core;
using OcharoMarketing.Application.Generations.Enums;
using OcharoMarketing.Application.Generations.Models;
using OcharoMarketing.Application.Generations.Repositories;
using OcharoMarketing.Application.Generations.Services;
using OcharoMarketing.Domain.Core.Extensions;
using OcharoMarketing.Domain.Generations.Enums;
using OcharoMarketing.Infrastructure.Cards.Extensions;
using OcharoMarketing.Infrastructure.Cards.Services;
using OcharoMarketing.Infrastructure.Generations.Constants;
using OcharoMarketing.Infrastructure.Import;
using OcharoMarketing.Infrastructure.Operations.Services;
using WoD.Sdk.Beta.Be.Foundation.Errors;
using WoD.Sdk.Beta.Be.Jobs.Core.PersonOperations;

namespace OcharoMarketing.Infrastructure.Generations.BackgroundServices;

/// <summary>Runs queued card renders and paid image jobs, each kind in a lane of its own.</summary>
/// <remarks>On shutdown a job that sent nothing returns to the queue; one that may have sent is unknown.</remarks>
public sealed partial class GenerationBackgroundService(
    IServiceScopeFactory scopeFactory,
    ILogger<GenerationBackgroundService> logger,
    WorkerHealthService health,
    IPersonOperationTracker operations,
    TimeProvider time,
    SqliteImportGate importGate) : BackgroundService
{
    private const string HealthId = "generation";

    private const string AccessLostMessage =
        "This job stopped because the person who asked for it no longer has access.";

    /// <inheritdoc />
    protected override Task ExecuteAsync(CancellationToken stoppingToken)
    {
        health.Started(HealthId);
        return Task.WhenAll(
            RunLaneAsync(GenerationJobType.Card, stoppingToken),
            RunLaneAsync(GenerationJobType.Image, stoppingToken));
    }

    private async Task RunLaneAsync(GenerationJobType kind, CancellationToken stoppingToken)
    {
        var isWaiting = false;
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                // Until import-sqlite copies the earlier store, a claim would write into the schema it must find empty.
                if (importGate.IsPending)
                {
                    if (!isWaiting)
                        LogLaneWaiting(kind, importGate.SourcePath);
                    isWaiting = true;
                    await Task.Delay(SqliteImportGate.CheckEvery, stoppingToken);
                    continue;
                }
                isWaiting = false;
                if (!await RunNextAsync(kind, stoppingToken))
                    await Task.Delay(GenerationJobConstants.IdleDelay, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { return; }
            catch (Exception exception)
            {
                health.Failed(HealthId);
                LogLanePaused(kind, exception.GetType().Name);
                await Task.Delay(GenerationJobConstants.FailureDelay, stoppingToken);
            }
        }
    }

    /// <summary>Claims and runs the lane's next job; false when none is due.</summary>
    private async Task<bool> RunNextAsync(GenerationJobType kind, CancellationToken stoppingToken)
    {
        using var scope = scopeFactory.CreateScope();
        var repository = scope.ServiceProvider.GetRequiredService<IGenerationJobRepository>();
        var claim = await repository.ClaimAsync(
            kind,
            time.GetUtcNow(),
            GenerationJobConstants.Lease,
            stoppingToken);
        health.Completed(HealthId);
        if (claim is null) return false;

        using var lease = Begin(claim, stoppingToken);
        var jobToken = lease?.CancellationToken ?? stoppingToken;
        try
        {
            jobToken.ThrowIfCancellationRequested();
            if (kind == GenerationJobType.Card)
                await RenderCardAsync(scope.ServiceProvider, repository, claim, jobToken);
            else
                await scope.ServiceProvider.GetRequiredService<IImageGenerationService>()
                    .ExecuteAsync(claim, jobToken);
        }
        catch (Exception) when (stoppingToken.IsCancellationRequested)
        {
            using var settle = Settle();
            await repository.ReleaseAsync(claim, settle.Token);
        }
        catch (Exception) when (lease?.CancelReason is not null)
        {
            LogJobStopped(claim.Id, lease.CancelReason);
            using var settle = Settle();
            await repository.FailAsync(
                claim,
                AccessLostMessage,
                await MayHaveSentAsync(repository, claim, settle.Token),
                settle.Token);
        }
        catch (Exception exception)
        {
            health.Failed(HealthId);
            LogJobFailed(kind, claim.Id, exception.GetType().Name);
            using var settle = Settle();
            var mayHaveSent = await MayHaveSentAsync(repository, claim, settle.Token);
            await repository.FailAsync(claim, Explain(kind, mayHaveSent, exception), mayHaveSent, settle.Token);
        }

        return true;
    }

    private static async Task RenderCardAsync(
        IServiceProvider services,
        IGenerationJobRepository repository,
        JobClaim claim,
        CancellationToken ct)
    {
        var payload = MarketingJson.Read<CardRenderPayload>(claim.PayloadJson);
        var cards = services.GetRequiredService<ICardRenderingService>();
        var assets = services.GetRequiredService<IAssetService>();

        var html = await payload.ToHtmlAsync(cards, assets, ct);
        var bytes = await cards.RenderPngAsync(html, ct);
        var image = await assets.SaveAsync(
            bytes,
            $"{payload.PresetId}-{claim.Id}.png",
            $"Deterministic card render; job {claim.Id}.",
            "card",
            ct,
            $"card-{claim.Id}");

        using var settle = Settle();
        await repository.CompleteAsync(claim, [image.Id], settle.Token);
    }

    /// <summary>Tells whether the job's paid call may have reached its provider.</summary>
    private static async Task<bool> MayHaveSentAsync(
        IGenerationJobRepository repository,
        JobClaim claim,
        CancellationToken ct) =>
        await repository.FindProgressAsync(claim, ct)
            is GenerationProgressStatus.Dispatched or GenerationProgressStatus.Generated;

    /// <summary>Words a failure for the operator; an unexpected one keeps its details to the log.</summary>
    private static string Explain(GenerationJobType kind, bool mayHaveSent, Exception exception)
    {
        if (mayHaveSent)
            return "External execution did not finish reliably. Inspect provider history before retrying.";

        var reason = exception switch
        {
            CardRenderingException or CardCompositionException => exception.Message,
            AppException refused => refused.Error.Message,
            _ => null,
        };
        if (kind == GenerationJobType.Card)
            return reason ?? "Local rendering failed. Check renderer setup and retry the card.";

        return $"Nothing was sent to the provider. {reason ?? "The job could not be prepared; queue it again."}";
    }

    /// <summary>Declares a job someone asked for: signing out leaves it running, losing access stops it.</summary>
    private PersonOperationLease? Begin(JobClaim claim, CancellationToken stoppingToken) =>
        claim.RequestedBy is not { } person ? null : operations.Begin(new PersonOperationDeclaration
        {
            Name = $"marketing-{claim.Kind.ToText()}",
            Subject = person.Subject,
            OrganizationId = person.OrganizationId,
            AcceptedAt = claim.AcceptedAt,
        }, stoppingToken);

    /// <summary>Bounds a write that must land even when the run was stopped.</summary>
    private static CancellationTokenSource Settle() => new(GenerationJobConstants.SettleTimeout);

    [LoggerMessage(EventId = 5001, Level = LogLevel.Information,
        Message = "{JobType} jobs wait for import-sqlite to import {Store}")]
    private partial void LogLaneWaiting(GenerationJobType jobType, string store);

    [LoggerMessage(EventId = 5002, Level = LogLevel.Warning,
        Message = "{JobType} jobs paused after {ExceptionType}; the lane tries again shortly")]
    private partial void LogLanePaused(GenerationJobType jobType, string exceptionType);

    [LoggerMessage(EventId = 5003, Level = LogLevel.Information, Message = "Marketing job {JobId} stopped: {Reason}")]
    private partial void LogJobStopped(string jobId, string reason);

    [LoggerMessage(EventId = 5004, Level = LogLevel.Warning,
        Message = "{JobType} job {JobId} failed with {ExceptionType}")]
    private partial void LogJobFailed(GenerationJobType jobType, string jobId, string exceptionType);
}
