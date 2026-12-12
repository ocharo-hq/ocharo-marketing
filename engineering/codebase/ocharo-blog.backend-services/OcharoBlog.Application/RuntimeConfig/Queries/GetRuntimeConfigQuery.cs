using WoD.Sdk.Beta.Be.Mediator.Cqrs;
using WoD.Sdk.Beta.Be.Mediator.Result;

namespace OcharoBlog.Application.RuntimeConfig.Queries;

/// <summary>Reads the configured public addresses served to the web app.</summary>
public sealed record GetRuntimeConfigQuery : IQuery<AppResult<IReadOnlyDictionary<string, string>>>;
