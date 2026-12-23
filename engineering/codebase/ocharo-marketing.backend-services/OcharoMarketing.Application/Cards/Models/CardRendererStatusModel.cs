namespace OcharoMarketing.Application.Cards.Models;

/// <summary>Represents whether this host can render cards and the PDF atlas.</summary>
/// <param name="IsAvailable">Whether a render can run.</param>
/// <param name="Message">Why it cannot; none when it can.</param>
public sealed record CardRendererStatusModel(bool IsAvailable, string? Message);
