namespace OcharoMarketing.Application.Generations.Models;

/// <summary>Represents suggested copy waiting for a person's review.</summary>
/// <param name="Text">The suggestion.</param>
/// <param name="Provider">The provider's key.</param>
/// <param name="Model">The provider's model; none when it names none.</param>
public sealed record TextAssistanceModel(string Text, string Provider, string? Model);
