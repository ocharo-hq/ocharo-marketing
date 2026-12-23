using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OcharoBlog.Application.Blog.Services;
using OcharoBlog.Domain.Blog;
using OcharoBlog.Infrastructure.Blog.Extensions;
namespace OcharoBlog.Infrastructure.Blog;

/// <summary>Published Platform identity wins; legacy kit is supported only when canonical Platform is
/// unconfigured.</summary>
public sealed partial class BrandKit(
    HttpClient http,
    IOptions<BlogOptions> options,
    ILogger<BrandKit> logger,
    IMemoryCache? cache = null) : IBrandKit
{
    /// <summary>Holds the cache key of the published brand kit.</summary>
    private const string CacheKey = "editorial.brand-kit";

    /// <inheritdoc />
    public async Task<BrandSnapshot?> GetAsync(CancellationToken ct)
    {
        if (cache is null) return await ReadAsync(ct);
        if (cache.TryGetValue(CacheKey, out BrandSnapshot? held)) return held;

        var kit = await ReadAsync(ct);
        cache.Set(CacheKey, kit, kit is null ? FeedCacheConstants.FailureLifetime : FeedCacheConstants.AnswerLifetime);
        return kit;
    }

    private async Task<BrandSnapshot?> ReadAsync(CancellationToken ct)
    {
        var canonical=options.Value.ReadsPlatform;
        if(options.Value.BrandOrigin is not {} origin)return null;
        try
        {
            var path=
                canonical
                    ? $"/api/public/v1/brands/{Uri.EscapeDataString(options.Value.BrandSlug)}"
                    : "/api/public/brand?app=blog";
            var kit=await http.GetFromJsonAsync<JsonElement>(origin+path,ct);
            var identity=canonical?kit.GetProperty("identity"):kit;
            if(canonical&&(kit.GetProperty("schemaVersion")
                .GetInt32()!=1||!Guid.TryParse(kit.GetProperty("release").GetProperty("id").GetString(),out _)))
                return null;
            var logos=identity.GetProperty("logos");
            var logo=
                logos.TryGetProperty(
                    "on-light",
                    out var light)?light:logos.TryGetProperty("master",out var master)?master:default;
            if(canonical&&logo.ValueKind==JsonValueKind.Object&&(
                !logo.TryGetProperty("provenance",out var p)||!p.TryGetProperty(
                    "approvedForPublication",
                    out var approved)||approved.ValueKind!=JsonValueKind.True))
                logo=default;
            var links=
                identity.GetProperty("links")
                    .EnumerateArray()
                    .Where(l=>!canonical||l.TryGetProperty("verified",out var v)&&v.ValueKind==JsonValueKind.True)
                .Select(l=>new SiteLink(l.GetProperty("label").GetString()??"",l.GetProperty("url").GetString()??""))
                .Where(l=>l.Label.Length>0&&Uri.TryCreate(l.Url,UriKind.Absolute,out var u)&&u.Scheme=="https")
                    .ToList();
            var release=
                canonical?kit.GetProperty("release")
                    .GetProperty("revision")
                    .GetInt32():kit.GetProperty("release")
                    .GetInt32();
            var sha=logo.ValueKind==JsonValueKind.Object?logo.GetProperty("sha256").GetString():null;
            var location=
                logo.ValueKind==JsonValueKind.Object?logo.GetProperty(canonical?"url":"fileUrl").GetString():null;
            var url=
                location is not null&&Uri.TryCreate(
                    new Uri(origin+"/"),
                    location,
                    out var absolute)&&absolute.Authority==new Uri(origin)
                    .Authority?absolute.ToString():null;
            // Brand's WoD Files id for the logo, so Editorial references the file instead of copying it; absent before
            // Files.
            var fileId=
                logo.ValueKind==JsonValueKind.Object&&logo.TryGetProperty(
                    "fileId",
                    out var file)&&file.ValueKind==JsonValueKind.String?file.GetString():null;
            return new(release,sha,url,links,canonical?null:Event(kit),string.IsNullOrWhiteSpace(fileId)?null:fileId);
        }
        catch(Exception e)when(e.IsFeedFailure(ct))
        {
            LogKitUnreadable(e.GetType().Name, (int?)(e as HttpRequestException)?.StatusCode);
            return null;
        }
    }
    public async Task<byte[]?> DownloadAsync(string url,CancellationToken ct)
    {
        if (options.Value.BrandOrigin is not { } origin
            || !Uri.TryCreate(url, UriKind.Absolute, out var address)
            || address.Authority != new Uri(origin).Authority
            || address.Scheme is not ("https" or "http"))
            return null;
        try
        {
            return await http.GetByteArrayAsync(url,ct);
        }
        catch(Exception e)when(e.IsFeedFailure(ct)){return null;}
    }
    private static BrandEvent? Event(JsonElement kit)
    {
        if(!kit.TryGetProperty("appearance",out var a)||a.ValueKind!=JsonValueKind.Object)return null;
        var label=a.TryGetProperty("linkLabel",out var l)?l.GetString():null;
        var url=a.TryGetProperty("linkUrl",out var u)?u.GetString():null;
        if(string.IsNullOrWhiteSpace(label)||url is null||!url.StartsWith("https://",StringComparison.Ordinal))
            return null;
        return new(a.GetProperty("name").GetString()??label,label,url,a.GetProperty("endsAt").GetDateTimeOffset());
    }

    [LoggerMessage(EventId = 2201, Level = LogLevel.Warning,
        Message = "Brand kit unreadable ({ExceptionType}, status {StatusCode}); pages keep the blog's own identity")]
    private partial void LogKitUnreadable(string exceptionType, int? statusCode);
}
