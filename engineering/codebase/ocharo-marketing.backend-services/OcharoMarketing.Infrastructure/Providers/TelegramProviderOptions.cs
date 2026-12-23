namespace OcharoMarketing.Infrastructure.Providers;

/// <summary>Configures the opt-in Telegram access with verified account and destination ids.</summary>
public sealed class TelegramProviderOptions
{
    public bool Enabled { get; set; }
    public string? BotToken { get; set; }
    public string? BotId { get; set; }
    public string? DestinationChatId { get; set; }
}
