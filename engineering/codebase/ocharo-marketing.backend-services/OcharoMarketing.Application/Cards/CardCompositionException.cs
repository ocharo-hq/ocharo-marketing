namespace OcharoMarketing.Application.Cards;

/// <summary>Reports a card composition that cannot be drawn, in words the operator can act on.</summary>
public sealed class CardCompositionException(string message) : Exception(message);
