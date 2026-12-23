using Microsoft.Extensions.Options;
using WoD.Sdk.Beta.Be.Foundation.Options;

namespace OcharoMarketing.Infrastructure.Providers;

/// <summary>Adds the rules each provider's settings must satisfy at startup.</summary>
/// <remarks>An unset value is no failure: the desk shows that connection as not configured.</remarks>
public static class ProviderSettingsExtensions
{
    private const string ModelRule = "must name a model by letters, digits, dots, dashes, underscores and colons";
    private const string GraphVersionRule = "must be a Graph API version, such as v25.0";

    /// <summary>Adds the OpenAI rules.</summary>
    /// <param name="rules">The settings' rules.</param>
    public static void ValidateProvider(this OptionsBuilder<OpenAiProviderOptions> rules) => rules
        .ValidateSetting(nameof(OpenAiProviderOptions.ImageModel), "model",
            settings => ProviderInput.IsModel(settings.ImageModel), ModelRule)
        .ValidateSetting(nameof(OpenAiProviderOptions.TextModel), "model",
            settings => ProviderInput.IsModel(settings.TextModel), ModelRule);

    /// <summary>Adds the Gemini rules.</summary>
    /// <param name="rules">The settings' rules.</param>
    public static void ValidateProvider(this OptionsBuilder<GeminiProviderOptions> rules) => rules
        .ValidateSetting(nameof(GeminiProviderOptions.ImageModel), "model",
            settings => ProviderInput.IsModel(settings.ImageModel), ModelRule);

    /// <summary>Adds the Telegram rules.</summary>
    /// <param name="rules">The settings' rules.</param>
    public static void ValidateProvider(this OptionsBuilder<TelegramProviderOptions> rules) => rules
        .ValidateSetting(nameof(TelegramProviderOptions.BotId), "id",
            settings => IsUnsetOr(settings.BotId, ProviderInput.IsTelegramAccountId), "must be the bot's numeric id")
        .ValidateSetting(nameof(TelegramProviderOptions.DestinationChatId), "id",
            settings => IsUnsetOr(settings.DestinationChatId, ProviderInput.IsTelegramChatId),
            "must be the chat's numeric id");

    /// <summary>Adds the X rules.</summary>
    /// <param name="rules">The settings' rules.</param>
    public static void ValidateProvider(this OptionsBuilder<XProviderOptions> rules) => rules
        .ValidateSetting(nameof(XProviderOptions.UserId), "id",
            settings => IsUnsetOr(settings.UserId, ProviderInput.IsNumericId), "must be the account's numeric id");

    /// <summary>Adds the Instagram rules.</summary>
    /// <param name="rules">The settings' rules.</param>
    public static void ValidateProvider(this OptionsBuilder<InstagramProviderOptions> rules) => rules
        .ValidateSetting(nameof(InstagramProviderOptions.GraphVersion), "version",
            settings => IsUnsetOr(settings.GraphVersion, ProviderInput.IsGraphVersion), GraphVersionRule);

    /// <summary>Adds the WhatsApp rules.</summary>
    /// <param name="rules">The settings' rules.</param>
    public static void ValidateProvider(this OptionsBuilder<WhatsAppProviderOptions> rules) => rules
        .ValidateSetting(nameof(WhatsAppProviderOptions.PhoneNumberId), "id",
            settings => IsUnsetOr(settings.PhoneNumberId, ProviderInput.IsNumericId),
            "must be the phone number's numeric id")
        .ValidateSetting(nameof(WhatsAppProviderOptions.GraphVersion), "version",
            settings => IsUnsetOr(settings.GraphVersion, ProviderInput.IsGraphVersion), GraphVersionRule);

    private static bool IsUnsetOr(string? value, Func<string?, bool> isValid) =>
        string.IsNullOrWhiteSpace(value) || isValid(value);
}
