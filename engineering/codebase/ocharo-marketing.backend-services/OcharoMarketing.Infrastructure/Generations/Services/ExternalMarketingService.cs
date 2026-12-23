using Microsoft.Extensions.Options;
using OcharoMarketing.Application.Deliveries.Models;
using OcharoMarketing.Application.Generations.Services;
using OcharoMarketing.Infrastructure.Core;
using OcharoMarketing.Infrastructure.Providers;

namespace OcharoMarketing.Infrastructure.Generations.Services;

/// <summary>Provides the server's configured provider connections, without their credentials.</summary>
public sealed class ExternalMarketingService(
    OpenAiProviderOptions openAi,
    GeminiProviderOptions gemini,
    TelegramProviderOptions telegram,
    XProviderOptions x,
    InstagramProviderOptions instagram,
    WhatsAppProviderOptions whatsApp,
    IOptionsMonitor<MarketingOptions> marketing) : IExternalMarketingService
{
    private const string Configured = "configured";
    private const string NotConfigured = "not-configured";
    private const string LiveHint = "Live publishing is on: an approved post goes out once it is queued.";
    private const string PlannedHint = "Live publishing is off: export approved posts and publish them by hand.";
    private const string ManualHint = "Credentials are set, but this channel has no delivery yet: publish by hand.";

    /// <inheritdoc />
    public IReadOnlyList<ConnectionModel> GetConnections()
    {
        var deliveryHint = marketing.CurrentValue.EnableLivePublishing ? LiveHint : PlannedHint;
        return
        [
            Connection(
                "openai",
                "OpenAI",
                "image",
                IsReady(openAi.Enabled, openAi.ApiKey),
                ["image-generation", "text-assistance"],
                "Image generation and text assistance run on request; each call is paid.",
                "Configure Providers:OpenAi server-side and explicitly enable it.",
                "https://platform.openai.com/docs/guides/image-generation"),
            Connection(
                "gemini",
                "Gemini",
                "image",
                IsReady(gemini.Enabled, gemini.ApiKey),
                ["image-generation"],
                "Image generation runs on request; each call is paid.",
                "Configure Providers:Gemini server-side and explicitly enable it.",
                "https://ai.google.dev/gemini-api/docs/image-generation"),
            Connection(
                "instagram",
                "Instagram",
                "social",
                IsReady(instagram.Enabled, instagram.AccessToken, instagram.GraphVersion),
                ["image-publishing"],
                ManualHint,
                "Professional account credentials and GraphVersion are required.",
                "https://developers.facebook.com/docs/instagram-platform/content-publishing/"),
            Connection(
                "telegram",
                "Telegram",
                "social",
                IsReady(telegram.Enabled, telegram.BotToken),
                ["text-publishing", "image-publishing"],
                deliveryHint,
                "Configure a bot with destination permission.",
                "https://core.telegram.org/bots/api"),
            Connection(
                "whatsapp",
                "WhatsApp Business",
                "social",
                IsReady(whatsApp.Enabled, whatsApp.AccessToken, whatsApp.PhoneNumberId, whatsApp.GraphVersion),
                ["business-messaging"],
                ManualHint,
                "Business phone, consent, template/window rules apply.",
                "https://developers.facebook.com/docs/whatsapp/cloud-api/"),
            Connection(
                "x",
                "X",
                "social",
                IsReady(x.Enabled, x.AccessToken, x.UserId),
                ["text-publishing", "image-publishing"],
                deliveryHint,
                "Configure authorized user access.",
                "https://docs.x.com/x-api/posts/create-post"),
        ];
    }

    /// <inheritdoc />
    public bool CanGenerate(string provider) => provider switch
    {
        "openai" => IsReady(openAi.Enabled, openAi.ApiKey),
        "gemini" => IsReady(gemini.Enabled, gemini.ApiKey),
        _ => false,
    };

    private static ConnectionModel Connection(
        string id,
        string name,
        string kind,
        bool isReady,
        string[] capabilities,
        string readyHint,
        string setupHint,
        string documentationUrl) =>
        new(
            id,
            name,
            kind,
            isReady ? Configured : NotConfigured,
            capabilities,
            isReady ? readyHint : setupHint,
            documentationUrl);

    private static bool IsReady(bool enabled, params string?[] settings) =>
        enabled && settings.All(value => !string.IsNullOrWhiteSpace(value));
}
