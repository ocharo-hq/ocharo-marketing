using OcharoMarketing.Application.Generations.Models;

namespace OcharoMarketing.Application.Generations.Services;

/// <summary>Defines the run of a claimed paid image job.</summary>
public interface IImageGenerationService
{
    /// <summary>Runs the job from its last durable step and records its outcome.</summary>
    /// <param name="claim">The claim.</param>
    /// <param name="cancellationToken">Stops the run; an answered call's images are kept regardless.</param>
    Task ExecuteAsync(JobClaim claim, CancellationToken cancellationToken);
}
