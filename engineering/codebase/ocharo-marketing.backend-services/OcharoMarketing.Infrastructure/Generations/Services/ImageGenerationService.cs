using Microsoft.Extensions.Logging;
using OcharoMarketing.Application.Assets.Services;
using OcharoMarketing.Application.Core;
using OcharoMarketing.Application.Core.Errors;
using OcharoMarketing.Application.Generations;
using OcharoMarketing.Application.Generations.Enums;
using OcharoMarketing.Application.Generations.Models;
using OcharoMarketing.Application.Generations.Repositories;
using OcharoMarketing.Application.Generations.Services;
using OcharoMarketing.Application.Providers;
using OcharoMarketing.Infrastructure.Generations.Constants;
using WoD.Sdk.Beta.Be.Foundation.Errors;
using WoD.Sdk.Beta.Be.Storage.Core;

namespace OcharoMarketing.Infrastructure.Generations.Services;

/// <summary>Provides paid image generation: one provider call per job, and repeated tries at storing it.</summary>
/// <remarks>The step is recorded before the call and after its answer, so a rerun never repeats the call.</remarks>
public sealed partial class ImageGenerationService(
    IEnumerable<IImageGenerationBroker> brokers,
    IExternalMarketingService connections,
    IGenerationJobRepository repository,
    IAssetService assets,
    IBlobRepository blobs,
    TimeProvider time,
    ILogger<ImageGenerationService> logger) : IImageGenerationService
{
    private const string KeptFolder = "generated";

    /// <summary>What a person reads of a call that may be paid for and brought no image.</summary>
    private const string UnknownMessage =
        "The image may be paid for, but none came back. Check the provider's history; a new request pays again.";

    /// <inheritdoc />
    public async Task ExecuteAsync(JobClaim claim, CancellationToken ct)
    {
        var request = MarketingJson.Read<ImageGenerationInput>(claim.PayloadJson);
        var answer = claim.Checkpoint is { Progress: GenerationProgressStatus.Generated } checkpoint
            ? await ReadKeptAsync(claim, checkpoint, ct)
            : await GenerateAsync(claim, request, ct);
        if (answer is null) return;

        await StoreAsync(claim, request.Provider, answer, ct);
    }

    /// <summary>Makes the paid call and keeps its images; null when the job already has its outcome.</summary>
    private async Task<Answer?> GenerateAsync(JobClaim claim, ImageGenerationInput request, CancellationToken ct)
    {
        if (!connections.CanGenerate(request.Provider))
        {
            await FailAsync(claim, "The provider was disabled before this job started.", isUncertain: false);
            return null;
        }

        var references = new List<ImageReference>();
        // Older queued jobs can carry a null reference list in their stored payload.
        foreach (var id in request.ReferenceAssetIds ?? [])
        {
            var asset = await assets.ReadAsync(id, ct);
            references.Add(new ImageReference(asset.Bytes, asset.Asset.ContentType, asset.Asset.FileName));
        }
        var broker = brokers.Single(item => item.Provider == request.Provider);

        await repository.CheckpointAsync(claim, new(GenerationProgressStatus.Dispatched), time.GetUtcNow(), ct);
        var result = await broker.GenerateAsync(
            new ImageGenerationRequest(
                request.Prompt,
                references,
                request.Model,
                SaveCheckpointAsync: (receipt, _) =>
                    CheckpointAsync(claim, new(GenerationProgressStatus.Dispatched, receipt))),
            ct);

        if (result is { Outcome: BrokerOutcome.Succeeded, Images.Count: > 0 })
            return await KeepAsync(claim, result);

        // An accepted call without an image was still paid for.
        var isUncertain = result.Outcome
            is BrokerOutcome.Ambiguous or BrokerOutcome.Pending or BrokerOutcome.Succeeded;
        if (ct.IsCancellationRequested)
        {
            if (!isUncertain)
                await CheckpointAsync(claim, new(GenerationProgressStatus.Claimed));
            ct.ThrowIfCancellationRequested();
        }
        await FailAsync(claim, isUncertain ? UnknownMessage : result.Message, isUncertain);

        return null;
    }

    /// <summary>Writes the paid images to this host, so a failed store never needs the provider again.</summary>
    private async Task<Answer> KeepAsync(JobClaim claim, ImageGenerationResult result)
    {
        using var settle = Settle();
        try
        {
            var kept = new List<KeptImageModel>();
            foreach (var image in result.Images)
            {
                var path = $"{KeptFolder}/{claim.Id}/{kept.Count + 1}.{Extension(image.ContentType)}";
                using var content = new MemoryStream(image.Data, false);
                await blobs.SaveAsync(path, content, image.ContentType, settle.Token);
                kept.Add(new KeptImageModel(path, image.ContentType));
            }
            await repository.CheckpointAsync(
                claim,
                new(GenerationProgressStatus.Generated, result.Receipt, result.Model, kept),
                time.GetUtcNow(),
                settle.Token);

            return new Answer(result.Model, result.Images, kept);
        }
        catch (Exception exception)
        {
            LogImagesNotKept(claim.Id, exception.GetType().Name);
            return new Answer(result.Model, result.Images, []);
        }
    }

    /// <summary>Reads the images an earlier run kept; null when they are gone and the job is settled.</summary>
    private async Task<Answer?> ReadKeptAsync(
        JobClaim claim,
        GenerationCheckpointModel checkpoint,
        CancellationToken ct)
    {
        var images = new List<GeneratedImage>();
        foreach (var kept in checkpoint.Images ?? [])
        {
            await using var stream = await blobs.OpenReadAsync(kept.Path, ct);
            if (stream is null) break;
            using var buffer = new MemoryStream();
            await stream.CopyToAsync(buffer, ct);
            images.Add(new GeneratedImage(buffer.ToArray(), kept.ContentType));
        }
        if (images.Count > 0 && images.Count == checkpoint.Images?.Count)
            return new Answer(checkpoint.Model, images, checkpoint.Images);

        await FailAsync(
            claim,
            "The image was generated, but its copy on the server is gone. Inspect the provider before retrying.",
            isUncertain: true);

        return null;
    }

    private async Task StoreAsync(JobClaim claim, string provider, Answer answer, CancellationToken ct)
    {
        var outputIds = new List<string>();
        try
        {
            foreach (var image in answer.Images)
            {
                var number = outputIds.Count + 1;
                var asset = await assets.SaveAsync(
                    image.Data,
                    $"{provider}-{claim.Id}-{number}.{Extension(image.ContentType)}",
                    $"Generated by {provider}; model {answer.Model ?? "provider default"}; job {claim.Id}. "
                        + "Requires product-fidelity review.",
                    "generated",
                    ct,
                    $"image-{claim.Id}-{number}");
                outputIds.Add(asset.Id);
            }
        }
        catch (Exception exception) when (!ct.IsCancellationRequested && answer.Kept.Count > 0)
        {
            await DeferStoreAsync(claim, exception);
            return;
        }

        using var settle = Settle();
        await repository.CompleteAsync(claim, outputIds.ToArray(), settle.Token);
        await DiscardKeptAsync(claim, answer.Kept, settle.Token);
    }

    /// <summary>Schedules another try at storing kept images, or ends the job when none can help.</summary>
    private async Task DeferStoreAsync(JobClaim claim, Exception exception)
    {
        var refusal = exception is AppException { Error: var error } && !MarketingErrors.IsUpstreamFailure(error)
            ? error.Message
            : null;
        if (refusal is not null
            || !GenerationRecoveryRules.HasAttemptsLeft(GenerationProgressStatus.Generated, claim.Attempt))
        {
            LogStoreAbandoned(claim.Id, claim.Attempt, exception.GetType().Name);
            await FailAsync(
                claim,
                $"The image was generated and is kept on the server, but could not be saved. {refusal}".TrimEnd(),
                isUncertain: true);
            return;
        }

        var delay = TimeSpan.FromTicks(Math.Min(
            GenerationJobConstants.FirstStoreDelay.Ticks << (claim.Attempt - 1),
            GenerationJobConstants.MaximumStoreDelay.Ticks));
        LogStoreRetried(
            claim.Id,
            claim.Attempt,
            exception.GetType().Name,
            (long)delay.TotalMilliseconds);
        using var settle = Settle();
        await repository.RetryLaterAsync(
            claim,
            "The image is ready; saving it is tried again.",
            time.GetUtcNow() + delay,
            settle.Token);
    }

    private async Task DiscardKeptAsync(JobClaim claim, IReadOnlyList<KeptImageModel> kept, CancellationToken ct)
    {
        try
        {
            foreach (var image in kept)
                await blobs.DeleteAsync(image.Path, ct);
        }
        catch (Exception exception)
        {
            LogKeptImagesLeft(claim.Id, exception.GetType().Name);
        }
    }

    private async Task CheckpointAsync(JobClaim claim, GenerationCheckpointModel checkpoint)
    {
        using var settle = Settle();
        await repository.CheckpointAsync(claim, checkpoint, time.GetUtcNow(), settle.Token);
    }

    private async Task FailAsync(JobClaim claim, string message, bool isUncertain)
    {
        using var settle = Settle();
        await repository.FailAsync(claim, message, isUncertain, settle.Token);
    }

    /// <summary>Bounds a write that must land even when the run was stopped.</summary>
    private static CancellationTokenSource Settle() => new(GenerationJobConstants.SettleTimeout);

    private static string Extension(string contentType) => contentType switch
    {
        "image/jpeg" => "jpg",
        "image/webp" => "webp",
        _ => "png",
    };

    [LoggerMessage(EventId = 5011, Level = LogLevel.Warning,
        Message = "Paid images of job {JobId} were not kept locally ({ExceptionType}); one store try is left")]
    private partial void LogImagesNotKept(string jobId, string exceptionType);

    [LoggerMessage(EventId = 5012, Level = LogLevel.Warning,
        Message = "Paid images of job {JobId} were not stored on attempt {Attempt} ({ExceptionType}); "
            + "the next try is in {DelayMs}ms")]
    private partial void LogStoreRetried(string jobId, int attempt, string exceptionType, long delayMs);

    [LoggerMessage(EventId = 5013, Level = LogLevel.Error,
        Message = "Paid images of job {JobId} were not stored after attempt {Attempt} ({ExceptionType}); "
            + "they stay in the blob folder")]
    private partial void LogStoreAbandoned(string jobId, int attempt, string exceptionType);

    [LoggerMessage(EventId = 5014, Level = LogLevel.Warning,
        Message = "Local copies of job {JobId}'s stored images were not deleted ({ExceptionType})")]
    private partial void LogKeptImagesLeft(string jobId, string exceptionType);

    /// <summary>Holds an answered call's images, and their local copies when keeping them worked.</summary>
    private sealed record Answer(
        string? Model,
        IReadOnlyList<GeneratedImage> Images,
        IReadOnlyList<KeptImageModel> Kept);
}
