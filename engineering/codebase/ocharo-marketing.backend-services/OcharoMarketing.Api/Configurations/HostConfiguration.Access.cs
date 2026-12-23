using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.DataProtection.KeyManagement;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;
using Npgsql;
using OcharoMarketing.Api.Access;
using OcharoMarketing.Api.Inquiries.RateLimits;
using OcharoMarketing.Persistence;
using OcharoMarketing.Persistence.Access;
using WoD.Sdk.Beta.Be.Caching.Postgres;
using WoD.Sdk.Beta.Be.Foundation.Options;
using WoD.Sdk.Beta.Be.Identity.Bff;
using WoD.Sdk.Beta.Be.Identity.Jwt;

namespace OcharoMarketing.Api.Configurations;

public static partial class HostConfiguration
{
    /// <summary>Holds the Data Protection application name used unless the settings name another.</summary>
    private const string DataProtectionApplication = "ocharo-marketing";

    /// <summary>Registers sign-in through Identity, the bound organization, the sessions and the key ring.</summary>
    /// <remarks>The sessions and the key ring live in the database, so a restart keeps a member signed in.</remarks>
    private static WebApplicationBuilder AddAccess(this WebApplicationBuilder builder)
    {
        builder.AddRelayTokens();
        builder.Services.AddIdentityBff();
        builder.Services.AddPostgresDistributedCache(cache => cache.Schema = MarketingSchema.CacheSchema);
        builder.Services.AddOptions<PostgresDistributedCacheOptions>().Configure<IConfiguration>(
            (cache, configuration) => cache.ConnectionString = ConnectionString(configuration) ?? string.Empty);
        builder.Services.AddValidatedSettings<MarketingAccessOptions>(
            builder.Configuration, MarketingAccessOptions.Section, rules => rules.ValidateSetting(
                nameof(MarketingAccessOptions.OrganizationId), "required",
                options => options.OrganizationId != Guid.Empty,
                "must name the Identity organization this Marketing instance serves"));
        // Resolve final configuration after test/deployment overrides have been applied.
        builder.Services.AddDataProtection();
        builder.Services.AddOptions<KeyManagementOptions>().Configure<NpgsqlDataSource>((options, dataSource) =>
            options.XmlRepository = new PostgresXmlRepository(dataSource));
        builder.Services.AddOptions<DataProtectionOptions>().Configure<IConfiguration>((options, configuration) =>
            options.ApplicationDiscriminator = configuration["DataProtection:ApplicationName"] is { Length: > 0 } name
                ? name
                : DataProtectionApplication);
        return builder;
    }

    /// <summary>Registers the check of the enquiry relay's service token, once an audience is configured.</summary>
    /// <remarks>Reads both addresses while the host is built, ahead of a test's own settings.</remarks>
    private static WebApplicationBuilder AddRelayTokens(this WebApplicationBuilder builder)
    {
        builder.Services.AddValidatedSettings<IdentityResourceSettings>(
            builder.Configuration, IdentityResourceSettings.SectionName, rules => rules.ValidateSetting(
                nameof(IdentityResourceSettings.Uri), "url",
                options => string.IsNullOrWhiteSpace(options.Uri)
                    || IdentityResourceSettings.HttpsAddress(options.Uri) is not null,
                "must be an absolute HTTPS address"));
        if (RelayAudience(builder.Configuration) is not { } audience
            || IdentityResourceSettings.HttpsAddress(builder.Configuration["Identity:Client:Authority"])
                is not { } issuer)
            return builder;
        builder.Services.AddJwtBearerAuthentication(options =>
        {
            options.Audience = audience;
            options.TrustedIssuers.Add(new TrustedIssuer { Issuer = issuer });
        });
        return builder;
    }

    /// <summary>Reads the audience the relay's token must name; null when Marketing takes no service token.</summary>
    private static string? RelayAudience(IConfiguration configuration) =>
        IdentityResourceSettings.HttpsAddress(
            configuration[$"{IdentityResourceSettings.SectionName}:{nameof(IdentityResourceSettings.Uri)}"]);

    /// <summary>Configures the session pipeline: HTTPS, the BFF, then the membership and permission check.</summary>
    private static IApplicationBuilder UseAccess(this IApplicationBuilder app)
    {
        app.Use(async (context, next) =>
        {
            if (context.Request.Path.StartsWithSegments("/api/identity") && !context.Request.IsHttps)
            {
                await Results.Problem(statusCode: 400, title: "HTTPS is required",
                    extensions: new Dictionary<string, object?> { ["code"] = "https_required" }).ExecuteAsync(context);
                return;
            }
            await next(context);
        });
        // Set here, as the host would else add both ahead of the proxy headers: a branch's middleware does not count.
        app.UseAuthentication();
        app.UseAuthorization();
        // Public routes skip the BFF: a visitor's form carries no CSRF token, even when the visitor is also signed in.
        app.UseWhen(context => !MarketingAccess.IsPublic(context.Request), branch => branch.UseIdentityBff());
        app.UseMiddleware<MarketingAccessMiddleware>();
        // The enquiry limit runs next and asks who sent the enquiry; no other route reads a service token.
        if (app.ApplicationServices.GetRequiredService<IOptions<AuthenticationOptions>>().Value.SchemeMap
            .ContainsKey(JwtBearerDefaults.AuthenticationScheme))
            app.UseWhen(OffersRelayToken, branch => branch.UseMiddleware<InquiryRelayMiddleware>());
        return app;
    }

    /// <summary>Whether a request offers a bearer token to the enquiry route.</summary>
    private static bool OffersRelayToken(HttpContext http) =>
        http.GetEndpoint()?.Metadata.GetMetadata<EnableRateLimitingAttribute>()?.PolicyName
            == InquiryRateLimitPolicy.Name
        && http.Request.Headers.Authorization.ToString().StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase);
}
