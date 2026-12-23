using System.Text.RegularExpressions;
using OcharoBlog.Application.Blog.Errors;
using OcharoBlog.Application.Blog.Models;
using OcharoBlog.Application.Blog.Repositories;
using OcharoBlog.Domain.Blog;
using OcharoBlog.Domain.Blog.Constants;
using WoD.Sdk.Beta.Be.Foundation.Results;

namespace OcharoBlog.Application.Blog.Services;

/// <summary>Reading sections.</summary>
public sealed partial class TopicService(IBlogRepository repository)
{
    public async Task<IReadOnlyList<TopicDocument>> ListAsync(CancellationToken ct)
    {
        return (await repository.GetTopicsAsync(ct))
            .OrderBy(t => t.SortOrder)
            .Select(t => BlogJson.Read<TopicDocument>(t.Json))
            .ToList();
    }

    /// <summary>Returns every topic in reading order with the revision a save sends back.</summary>
    public async Task<IReadOnlyList<TopicModel>> GetAllAsync(CancellationToken ct)
    {
        return (await repository.GetTopicsAsync(ct)).OrderBy(t => t.SortOrder).Select(ToModel).ToList();
    }

    /// <summary>Creates a topic (revision 0) or replaces the revision the editor read.</summary>
    public async Task<Result<TopicModel>> SaveAsync(
        TopicDocument topic,
        int? expectedRevision,
        CancellationToken ct)
    {
        if (!Key().IsMatch(topic.Key) || topic.Key.Length > KeyBounds.TopicKeyMaxLength)
            return Result<TopicModel>.Fail(BlogErrors.Invalid("Topic key must be a short lowercase slug."));
        if (topic.Texts().FindRefusal() is { } unreadable) return Result<TopicModel>.Fail(unreadable);
        if (string.IsNullOrWhiteSpace(topic.Name) || string.IsNullOrWhiteSpace(topic.Short))
            return Result<TopicModel>.Fail(BlogErrors.Invalid("A topic needs a name and a short label."));
        if (expectedRevision is not { } expected)
            return Result<TopicModel>.Fail(
                BlogErrors.Invalid("Send the revision you edited (expectedRevision, 0 for a new topic)."));
        var translations = topic.Translations?
            .Where(t => t.Key is "uz" or "ru" && !string.IsNullOrWhiteSpace(t.Value.Name))
            .ToDictionary(t => t.Key, t => Translation(t.Value));
        var normalized = topic with
        {
            Name = topic.Name.Trim(),
            Short = topic.Short.Trim(),
            Description = topic.Description?.Trim() ?? "",
            Translations = translations is { Count: > 0 } ? translations : null,
        };
        var record = new TopicRecord
        {
            Key = normalized.Key,
            SortOrder = normalized.SortOrder,
            Json = BlogJson.Write(normalized),
        };
        return (await repository.SaveTopicAsync(record, ct, expected)).Map(ToModel);
    }

    /// <summary>Deletes a topic that only archived stories may still name; returns its key.</summary>
    public Task<Result<string>> DeleteAsync(string key, CancellationToken ct)
    {
        return repository.DeleteTopicAsync(key, ct);
    }

    private static TopicModel ToModel(TopicRecord record)
    {
        var topic = BlogJson.Read<TopicDocument>(record.Json);
        return new TopicModel(
            topic.Key,
            topic.Name,
            topic.Short,
            topic.Description,
            topic.SortOrder,
            topic.Translations,
            record.Revision);
    }

    private static TopicText Translation(TopicText text)
    {
        var name = text.Name.Trim();
        var label = string.IsNullOrWhiteSpace(text.Short) ? name : text.Short.Trim();
        return new TopicText(name, label, text.Description?.Trim() ?? "");
    }

    [GeneratedRegex("^[a-z0-9]+(?:-[a-z0-9]+)*$")]
    private static partial Regex Key();
}

/// <summary>Public-site presentation settings.</summary>
public sealed class SiteSettingsService(IBlogRepository repository)
{
    public const string SettingsId = "site";

    public async Task<SettingsEnvelope> GetAsync(CancellationToken ct)
    {
        var record = await repository.FindSettingsAsync(ct);
        return record is null ? new SettingsEnvelope(new SiteSettings(), 0) : ToEnvelope(record);
    }

    public async Task<Result<SettingsEnvelope>> SaveAsync(
        SiteSettings settings,
        int expectedRevision,
        CancellationToken ct)
    {
        if (settings.Texts().FindRefusal() is { } unreadable) return Result<SettingsEnvelope>.Fail(unreadable);
        if (string.IsNullOrWhiteSpace(settings.Title))
            return Result<SettingsEnvelope>.Fail(BlogErrors.Invalid("The site needs a title."));
        if (settings.BaseUrl is { Length: > 0 } baseUrl
            && (!Uri.TryCreate(baseUrl, UriKind.Absolute, out var uri) || uri.Scheme is not ("https" or "http")))
            return Result<SettingsEnvelope>.Fail(BlogErrors.Invalid("Base URL must be an absolute http(s) address."));
        foreach (var link in settings.Links)
        {
            if (!Uri.TryCreate(link.Url, UriKind.Absolute, out var linkUri) || linkUri.Scheme != Uri.UriSchemeHttps)
                return Result<SettingsEnvelope>.Fail(
                    BlogErrors.Invalid($"Footer link '{link.Label}' needs an https:// address."));
        }
        var normalized = settings with
        {
            BaseUrl = string.IsNullOrWhiteSpace(settings.BaseUrl) ? null : settings.BaseUrl.TrimEnd('/'),
            LogoSha256 = Trimmed(settings.LogoSha256),
            HeroSha256 = Trimmed(settings.HeroSha256),
            BandSha256 = Trimmed(settings.BandSha256),
            FeaturedSlug = Trimmed(settings.FeaturedSlug),
        };
        (string? Sha256, string Name)[] images =
        [
            (normalized.LogoSha256, "logo"),
            (normalized.HeroSha256, "hero image"),
            (normalized.BandSha256, "band image"),
        ];
        var missing = await repository.GetMissingMediaAsync(images.Select(i => i.Sha256).OfType<string>().ToList(), ct);
        foreach (var (sha256, name) in images)
        {
            if (sha256 is not null && missing.Contains(sha256))
                return Result<SettingsEnvelope>.Fail(BlogErrors.Invalid($"Upload the {name} before using it."));
        }

        var record = new SiteSettingsRecord { Id = SettingsId, Json = BlogJson.Write(normalized) };
        var saved = await repository.SaveSettingsAsync(record, expectedRevision, ct);
        return saved.Map(ToEnvelope);
    }

    private static SettingsEnvelope ToEnvelope(SiteSettingsRecord stored)
    {
        return new SettingsEnvelope(BlogJson.Read<SiteSettings>(stored.Json), stored.Revision);
    }

    private static string? Trimmed(string? text)
    {
        return string.IsNullOrWhiteSpace(text) ? null : text.Trim();
    }
}
