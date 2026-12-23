using OcharoMarketing.Application.Assets.Services;
using OcharoMarketing.Application.Core;
using OcharoMarketing.Application.Core.Constants;
using OcharoMarketing.Application.Core.Errors;
using OcharoMarketing.Application.Core.Repositories;
using OcharoMarketing.Application.Generations.Commands;
using OcharoMarketing.Application.Generations.Models;
using OcharoMarketing.Application.Generations.Repositories;
using OcharoMarketing.Application.Generations.Services;
using OcharoMarketing.Application.Products.Repositories;
using OcharoMarketing.Domain.Core.Enums;
using OcharoMarketing.Domain.Generations.Enums;
using OcharoMarketing.Infrastructure.Products.Services;
using WoD.Sdk.Beta.Be.Foundation.Errors;
using WoD.Sdk.Beta.Be.Mediator.Cqrs;
using WoD.Sdk.Beta.Be.Mediator.Result;

namespace OcharoMarketing.Infrastructure.Generations.CommandHandlers;

/// <summary>Handles <see cref="GenerationJobQueueCommand"/>; a repeat gets the first job as it stands.</summary>
internal sealed class GenerationJobQueueCommandHandler(
    IGenerationJobRepository repository,
    IProductRepository products,
    IAssetService assets,
    IExternalMarketingService external,
    IWriteOperationRepository operations,
    TimeProvider time)
    : ICommandHandler<GenerationJobQueueCommand, AppResult<GenerationJobModel>>
{
    /// <inheritdoc />
    public async ValueTask<AppResult<GenerationJobModel>> HandleAsync(
        GenerationJobQueueCommand request,
        CancellationToken ct)
    {
        var id = await operations.RunAsync(
            request.WriteOperation,
            WriteOperationType.ImageGeneration,
            request.Input,
            token => QueueAsync(request, token),
            ct);

        return AppResult<GenerationJobModel>.Ok(await repository.GetJobAsync(id, ct));
    }

    /// <summary>Queues a job for the input and returns its id; refuses what no provider could be asked.</summary>
    private async Task<string> QueueAsync(GenerationJobQueueCommand request, CancellationToken ct)
    {
        var input = request.Input;
        if (!external.CanGenerate(input.Provider))
            throw new AppException(MarketingErrors.Conflict(
                ConflictReasonConstants.NotConfigured,
                "This image provider is not enabled and configured."));
        if (string.IsNullOrWhiteSpace(input.Prompt) || input.Prompt.Length > 12000)
            throw new AppException(MarketingErrors.Invalid("Provide a generation prompt under 12000 characters."));
        if (input.ProductId is not null)
        {
            if (await products.FindProductAsync(input.ProductId, ct) is not { } product)
                throw new AppException(MarketingErrors.NotFound("Product not found."));
            ProductRules.RequireListed(product);
        }
        if (input.ReferenceAssetIds.Length > 5)
            throw new AppException(MarketingErrors.Invalid("Select at most five reference images."));
        foreach (var reference in input.ReferenceAssetIds)
            await assets.ReadAsync(reference, ct);

        var job = new GenerationJobModel(
            Guid.NewGuid().ToString("N"),
            GenerationJobType.Image,
            input.Provider,
            input.Prompt,
            input.ProductId,
            GenerationJobStatus.Queued,
            time.GetUtcNow(),
            [],
            null)
        {
            ReferenceAssetIds = input.ReferenceAssetIds,
            Model = input.Model,
        };
        await repository.EnqueueAsync(
            job,
            MarketingJson.Write(input),
            request.Requester,
            ct);

        return job.Id;
    }
}
