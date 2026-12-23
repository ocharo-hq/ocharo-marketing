using Microsoft.EntityFrameworkCore;
using OcharoMarketing.Application.Core;
using OcharoMarketing.Application.Generations.Models;
using OcharoMarketing.Domain.Generations.Entities;
using OcharoMarketing.Domain.Generations.Enums;

namespace OcharoMarketing.Persistence.Generations.Extensions;

/// <summary>Extends a generation job query with its application models.</summary>
internal static class GenerationJobQueryExtensions
{
    /// <summary>Reads the jobs in order, each image job with the references and model asked for.</summary>
    /// <param name="jobs">The jobs to read.</param>
    /// <param name="ct">Cancels the read.</param>
    internal static async Task<IReadOnlyList<GenerationJobModel>> ToModelsAsync(
        this IQueryable<GenerationJobRecord> jobs,
        CancellationToken ct)
    {
        // A card's payload can be an earlier release's whole document, so only an image job's request is read.
        var rows = await jobs
            .Select(x => new { x.Json, Request = x.Kind == GenerationJobType.Image ? x.PayloadJson : null })
            .ToListAsync(ct);

        return rows.Select(x => Read(x.Json, x.Request)).ToArray();
    }

    private static GenerationJobModel Read(string json, string? requestJson)
    {
        var job = MarketingJson.Read<GenerationJobModel>(json);
        if (requestJson is null) return job;

        var request = MarketingJson.Read<ImageGenerationInput>(requestJson);
        return job with { ReferenceAssetIds = request.ReferenceAssetIds ?? [], Model = request.Model };
    }
}
