using WoD.Sdk.Beta.Be.Foundation.Naming;

namespace OcharoMarketing.Domain.Core.Extensions;

/// <summary>Extends the closed vocabularies with the text their columns, documents and wire values hold.</summary>
public static class VocabularyExtensions
{
    /// <summary>The one casing of every vocabulary's text, such as <c>verification-failed</c>.</summary>
    public const CaseStyle Style = CaseStyle.Kebab;

    /// <summary>Returns a member's text.</summary>
    /// <param name="value">The member.</param>
    public static string ToText<TEnum>(this TEnum value) where TEnum : struct, Enum =>
        EnumNameMapper<TEnum>.ToLabel(value, Style);

    /// <summary>Finds the member a text names; false for a text outside the vocabulary.</summary>
    /// <param name="text">The text, such as <c>telegram</c>.</param>
    /// <param name="value">The member; the default one when the text names none.</param>
    public static bool TryParse<TEnum>(string? text, out TEnum value) where TEnum : struct, Enum =>
        EnumNameMapper<TEnum>.TryParse(text, Style, out value);
}
