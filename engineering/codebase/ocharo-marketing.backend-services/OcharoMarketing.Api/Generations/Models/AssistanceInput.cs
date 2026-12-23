using System.Text.Json.Serialization;
using OcharoMarketing.Domain.Core.Enums;

namespace OcharoMarketing.Api.Generations.Models;

/// <summary>Represents the body of a paid text suggestion.</summary>
public sealed record AssistanceInput(
    [property: JsonRequired] Guid OperationId,
    string Prompt,
    string Operation = "copy",
    LocaleType Locale = LocaleType.En);
