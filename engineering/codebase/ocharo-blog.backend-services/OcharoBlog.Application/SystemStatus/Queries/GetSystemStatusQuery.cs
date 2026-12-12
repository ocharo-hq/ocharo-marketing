using OcharoBlog.Application.SystemStatus.Models;
using WoD.Sdk.Beta.Be.Mediator.Cqrs;
using WoD.Sdk.Beta.Be.Mediator.Result;

namespace OcharoBlog.Application.SystemStatus.Queries;

/// <summary>Reads the public liveness information for this service.</summary>
public sealed record GetSystemStatusQuery(string Version) : IQuery<AppResult<ServiceStatus>>;
