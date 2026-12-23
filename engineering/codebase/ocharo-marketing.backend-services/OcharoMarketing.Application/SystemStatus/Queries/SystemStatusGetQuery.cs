using OcharoMarketing.Application.SystemStatus.Models;
using WoD.Sdk.Beta.Be.Mediator.Cqrs;
using WoD.Sdk.Beta.Be.Mediator.Result;

namespace OcharoMarketing.Application.SystemStatus.Queries;

/// <summary>Reads the public liveness information for this service.</summary>
public sealed record SystemStatusGetQuery(string Version) : IQuery<AppResult<ServiceStatus>>;
