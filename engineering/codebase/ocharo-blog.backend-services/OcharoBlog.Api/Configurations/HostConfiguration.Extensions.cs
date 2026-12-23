using OcharoBlog.Application.SystemStatus.Queries;
using System.Data.Common;
using System.Globalization;
using System.Reflection;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Npgsql;
using OcharoBlog.Api.Access;
using OcharoBlog.Api.Blog;
using OcharoBlog.Infrastructure.RuntimeConfig.Settings;
using OcharoBlog.Api.Blog.Controllers;
using OcharoBlog.Api.Blog.Errors;
using OcharoBlog.Api.Blog.Requests;
using OcharoBlog.Application.Blog.Models;
using OcharoBlog.Application.Blog.Queries;
using OcharoBlog.Application.Blog.Repositories;
using OcharoBlog.Application.Blog.Services;
using OcharoBlog.Application.Blog.Settings;
using OcharoBlog.Application.Blog.Site;
using OcharoBlog.Domain.Blog.Constants;
using OcharoBlog.Infrastructure;
using OcharoBlog.Infrastructure.Blog;
using OcharoBlog.Infrastructure.Blog.Integrations.Marketing;
using OcharoBlog.Persistence;
using OcharoBlog.Persistence.Blog;
using OcharoBlog.Persistence.Blog.Errors;
using OcharoBlog.Persistence.Import;
using WoD.Sdk.Beta.Be.Data.Abstractions;
using WoD.Sdk.Beta.Be.Data.EntityFrameworkCore;
using WoD.Sdk.Beta.Be.Data.EntityFrameworkCore.Postgres;
using WoD.Sdk.Beta.Be.Data.Migrations.Bespoke;
using WoD.Sdk.Beta.Be.Files.Client;
using WoD.Sdk.Beta.Be.Foundation.Configuration.ConfigCheck;
using WoD.Sdk.Beta.Be.Foundation.Errors;
using WoD.Sdk.Beta.Be.Foundation.Options;
using WoD.Sdk.Beta.Be.Http.Auth.OAuth2ClientCredentials;
using WoD.Sdk.Beta.Be.Identity.Bff;
using WoD.Sdk.Beta.Be.Identity.Signals;
using WoD.Sdk.Beta.Be.Jobs.Core;
using WoD.Sdk.Beta.Be.Media.Images;
using WoD.Sdk.Beta.Be.Mediator;
using WoD.Sdk.Beta.Be.Mediator.Validation;
using WoD.Sdk.Beta.Be.Foundation.Validation;
using WoD.Sdk.Beta.Be.Meta;
using WoD.Sdk.Beta.Be.Observability.HealthChecks;
using WoD.Sdk.Beta.Be.Storage.Core;
using WoD.Sdk.Beta.Be.Storage.FileSystem;
using WoD.Sdk.Beta.Be.Web.ErrorMapping;
using WoD.Sdk.Beta.Be.Web.Hosting;
using WoD.Sdk.Beta.Be.Web.Json;
using WoD.Sdk.Beta.Be.Web.ProblemDetails;

namespace OcharoBlog.Api.Configurations;

public static partial class HostConfiguration
{
    /// <summary>Names the service in telemetry and in the <c>config check</c> result.</summary>
    private const string ServiceName = "ocharo-blog";

    /// <summary>Registers the SDK boot bundle and the HTTP problem-details boundary: forwarded headers trusted
    /// only from loopback and <c>Deployment:TrustedProxies</c>, the Studio served under <c>/studio/</c>, and the
    /// public pages free to embed images from WoD Files, Catalogue and Brand.</summary>
    private static WebApplicationBuilder AddHostDefaults(this WebApplicationBuilder builder)
    {
        builder.AddApiDefaults(options =>
        {
            options.ServiceName = ServiceName;
            // Behind the TLS-terminating ingress, same-origin write checks need the forwarded scheme.
            options.TrustProxiesFrom(builder.Configuration.GetSection("Deployment"));
            // Public pages and previews show cross-origin images that send no CORP opt-in; other origins embed /media.
            options.EnableCrossOriginEmbedderPolicy = false;
            options.CrossOriginEmbeddingPaths.Add("/media");
            options.SpaHosting = ConfigureStudioHosting;
        });
        builder.Services.AddHttpProblemDetails();
        return builder;
    }

    /// <summary>Configures the Studio's bundle in <c>wwwroot/studio/</c> under its own prefix: a bare <c>/studio</c>
    /// redirects to <c>/studio/</c>, its hashed assets cache for a year, an unmatched page under it falls back to its
    /// shell, and every other unmatched route answers the API guard's 404.</summary>
    private static void ConfigureStudioHosting(SpaHostingOptions studio)
    {
        studio.PathPrefix = "/studio";
    }

    /// <summary>Registers the Marketing enquiry client and the per-visitor limit on the public enquiry route.</summary>
    private static WebApplicationBuilder AddInquiries(this WebApplicationBuilder builder)
    {
        builder.Services.AddTransient<MarketingRelayCredentialHandler>();
        builder.Services.AddHttpClient<MarketingInquiryClient>(
                "ocharo-inquiries",
                client => client.Timeout = TimeSpan.FromSeconds(10))
            .AddHttpMessageHandler<MarketingRelayCredentialHandler>();
        builder.Services
            .AddHttpClient(
                MarketingRelayCredentialHandler.ClientName,
                client => client.Timeout = MarketingRelayCredentialHandler.Deadline)
            .ConfigurePrimaryHttpMessageHandler(() => new MarketingRelayCredentialHandler.Terminus())
            .AddOwnCredentials((options, configuration) =>
            {
                options.Resource = Uri.TryCreate(configuration["Blog:MarketingBaseUrl"], UriKind.Absolute, out var site)
                    ? site.AbsoluteUri
                    : null;
                options.Scope = MarketingRelayCredentialHandler.Scope;
            });
        builder.Services.AddRateLimiter(limiter =>
            limiter.AddPolicy(PublicInquiriesController.RateLimitPolicy, new InquiryRateLimit()));
        return builder;
    }

    /// <summary>Has a client call as Editorial itself, by service tokens of its own Identity client.</summary>
    /// <remarks>Reads the settings late, so a test host's win; an unset one fails the call, never the boot.</remarks>
    /// <param name="client">The client.</param>
    /// <param name="configure">Names what the token is for.</param>
    private static void AddOwnCredentials(
        this IHttpClientBuilder client,
        Action<OAuth2ClientCredentialsOptions, IConfiguration> configure)
    {
        client.AddOAuth2ClientCredentials(_ => { });
        client.Services.AddOptions<OAuth2ClientCredentialsOptions>(client.Name)
            .Configure<IConfiguration>((options, configuration) =>
            {
                options.TokenEndpoint =
                    Uri.TryCreate(
                        $"{configuration["Identity:Client:Authority"]?.TrimEnd('/')}/connect/token",
                        UriKind.Absolute,
                        out var endpoint)
                        ? endpoint
                        : null;
                options.ClientId = configuration["Identity:Client:ClientId"] ?? "";
                options.ClientSecret = configuration["Identity:Client:ClientSecret"] ?? "";
                configure(options, configuration);
            });
    }

    /// <summary>Limits each visitor to six enquiries a minute.</summary>
    private sealed class InquiryRateLimit : IRateLimiterPolicy<string>
    {
        private const int EnquiriesPerMinute = 6;

        private const string Refusal = "Too many enquiries from your connection. Wait a minute, then send again.";

        /// <inheritdoc />
        public Func<OnRejectedContext, CancellationToken, ValueTask>? OnRejected => RefuseAsync;

        /// <inheritdoc />
        public RateLimitPartition<string> GetPartition(HttpContext httpContext) =>
            // A trusted proxy's visitor is already in RemoteIpAddress, an IPv6 one as its /64.
            RateLimitPartition.GetFixedWindowLimiter(
                httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = EnquiriesPerMinute,
                    Window = TimeSpan.FromMinutes(1),
                    QueueLimit = 0,
                });

        /// <summary>Answers a refused enquiry with when to retry: a page to a form, a problem to a script.</summary>
        private static async ValueTask RefuseAsync(OnRejectedContext rejected, CancellationToken ct)
        {
            var http = rejected.HttpContext;
            if (rejected.Lease.TryGetMetadata(MetadataName.RetryAfter, out var wait))
                http.Response.Headers.RetryAfter =
                    Math.Ceiling(wait.TotalSeconds).ToString(CultureInfo.InvariantCulture);
            if (http.Request.HasFormContentType)
            {
                var page = await http.RequestServices.GetRequiredService<ISender>()
                    .SendAsync(new InquiryPageGetQuery { Outcome = new InquiryOutcome(null, Refusal) }, ct);
                await Results.Content(
                        page.Match(ok => ok.Data.Content, fail => throw fail.Error.ToException()),
                        "text/html; charset=utf-8",
                        statusCode: StatusCodes.Status429TooManyRequests)
                    .ExecuteAsync(http);
                return;
            }

            await Results.Problem(
                    statusCode: StatusCodes.Status429TooManyRequests,
                    detail: Refusal,
                    extensions: new Dictionary<string, object?> { ["code"] = nameof(AppErrorType.TooManyRequests) })
                .ExecuteAsync(http);
        }
    }

    /// <summary>Holds the key naming the SQLite store an earlier release kept, which <c>import-sqlite</c> copies once;
    /// the image sets <c>Data Source=/data/ocharo-blog.db</c>.</summary>
    private const string SqliteStoreKey = "ConnectionStrings:OcharoBlog";

    /// <summary>Registers PostgreSQL over <c>DatabaseSettings:ConnectionString</c> (<c>DB_CONNECTION</c> wins) with EF
    /// as the pure mapper of the <c>blog</c> set, its readiness check on <c>/health</c>, and the import of the SQLite
    /// store an earlier release kept, with the gate that holds writes back until it ran.</summary>
    private static WebApplicationBuilder AddPostgresDatabase(this WebApplicationBuilder builder)
    {
        // Resolved late, so a test host's settings win; a migrate run connects every set through
        // Migrations:ConnectionString.
        builder.Services.AddSingleton(provider => new DatabaseSettings
        {
            ConnectionString = DatabaseConnection(provider.GetRequiredService<IConfiguration>())
                ?? throw new InvalidOperationException("Set DatabaseSettings:ConnectionString or DB_CONNECTION."),
        });
        builder.Services.AddNpgsqlDataSource();
        builder.Services.AddDataSourceConnectionFactory();
        builder.Services.AddDbContext<OcharoBlogDbContext>((provider, options) => options
            .UseNpgsql(provider.GetRequiredService<NpgsqlDataSource>())
            .UseSnakeCaseNamingConvention());
        // The named set owns schema `blog` of the product database Desk and Identity share; the default set's history
        // in `public` is Desk's, so Editorial registers none.
        builder.Services.AddDatabaseBespokeMigrationSet(BlogSchema.MigrationSet, typeof(OcharoBlogDbContext).Assembly,
            migration =>
            {
                migration.SchemaName = BlogSchema.Name;
                migration.SchemaOwner = BlogSchema.Owner;
                migration.Version = MigrationVersionMapper.ToVersion(typeof(HostConfiguration).Assembly);
                // The assembly version, never the informational one: a local build's is `dev`, which names no release.
                migration.Release = typeof(OcharoBlogDbContext).Assembly.GetName().Version?.ToString(3);
                // The image receipts key into Identity's organizations and accounts: its set applies first, and the
                // step refuses before any SQL while it is missing or below the level that publishes them.
                migration.DependsOn(BlogSchema.IdentitySet, BlogSchema.IdentityLevel);
            });
        builder.Services.AddHealthChecks().AddDatabaseReadinessCheck<OcharoBlogDbContext>();
        builder.Services.AddSingleton(provider => new SqliteImportGate(SqliteStorePath(provider)));
        builder.Services.AddScoped<SqliteImporter>();
        return builder;
    }

    /// <summary>Reads the database connection: <c>DB_CONNECTION</c>, else <c>DatabaseSettings:ConnectionString</c>;
    /// null when both are blank.</summary>
    private static string? DatabaseConnection(IConfiguration configuration) =>
        new[] { configuration["DB_CONNECTION"], configuration["DatabaseSettings:ConnectionString"] }
            .FirstOrDefault(value => !string.IsNullOrWhiteSpace(value));

    /// <summary>Resolves the SQLite store's full path from <see cref="SqliteStoreKey"/>, relative to the content root;
    /// null for a blank or in-memory one.</summary>
    private static string? SqliteStorePath(IServiceProvider provider)
    {
        var raw = provider.GetRequiredService<IConfiguration>()[SqliteStoreKey]
            ?? "Data Source=App_Data/ocharo-blog.db";
        var file = new SqliteConnectionStringBuilder(raw).DataSource;
        return string.IsNullOrWhiteSpace(file) || file == ":memory:"
            ? null
            : Path.GetFullPath(file, provider.GetRequiredService<IHostEnvironment>().ContentRootPath);
    }

    /// <summary>Registers blog settings, records, editorial services, seeding and scheduled publishing.</summary>
    private static WebApplicationBuilder AddBlog(this WebApplicationBuilder builder)
    {
        builder.Services
            .AddSettingsRoot(BlogOptions.Section)
            .AddValidatedSettings<BlogOptions>(builder.Configuration, BlogOptions.Section, ValidateBlog);
        builder.Services.AddScoped<IBlogRepository, BlogRepository>();
        builder.Services.AddScoped<ArticleService>();
        builder.Services.AddScoped<TopicService>();
        builder.Services.AddScoped<SiteSettingsService>();
        builder.Services.AddScoped<BlogSeeder>();
        builder.Services.AddScoped<EditorialStarterImporter>();
        builder.Services.AddScoped<ScheduledPublisher>();
        builder.Services.AddPeriodicJob<ScheduledPublisher>(
            "scheduled-publishing",
            (publisher, ct) => publisher.PublishDueAsync(ct),
            (job, services) =>
                job.Interval = TimeSpan.FromSeconds(services.GetRequiredService<BlogOptions>().SchedulerSeconds));
        return builder;
    }

    private const string HttpsAddressRule = "must be an https address without credentials, query or fragment";

    /// <summary>States the rules <c>Blog</c> settings must satisfy at boot and at <c>config check</c>.</summary>
    private static void ValidateBlog(OptionsBuilder<BlogOptions> blog) => blog
        .ValidateSetting(nameof(BlogOptions.OrganizationId), "required",
            options => options.OrganizationId != Guid.Empty,
            "must name the Identity organization this Editorial instance belongs to")
        .ValidateSetting(nameof(BlogOptions.DataRoot), "required",
            options => !string.IsNullOrWhiteSpace(options.DataRoot),
            "must name the folder for blobs and keys")
        .ValidateSetting(nameof(BlogOptions.SchedulerSeconds), "range",
            options => options.SchedulerSeconds == 0 || options.SchedulerSeconds >= BlogOptions.MinimumSchedulerSeconds,
            $"must be 0 (off) or at least {BlogOptions.MinimumSchedulerSeconds}")
        .ValidateSetting(nameof(BlogOptions.PreviewSize), "range",
            options => options.PreviewSize > 0, "must be positive")
        .ValidateSetting(nameof(BlogOptions.MaximumImageBytes), "range",
            options => options.MaximumImageBytes is > 0 and <= MediaBounds.MaxBytes,
            $"must be 1 to {MediaBounds.MaxBytes} bytes")
        .ValidateSetting(nameof(BlogOptions.BrandSlug), "slug",
            options => BlogOptions.IsSlug(options.BrandSlug),
            "must be lowercase letters and digits joined by single hyphens")
        .ValidateAddress(nameof(BlogOptions.PlatformBaseUrl), options => options.PlatformBaseUrl)
        .ValidateAddress(nameof(BlogOptions.CatalogueBaseUrl), options => options.CatalogueBaseUrl)
        .ValidateAddress(nameof(BlogOptions.BrandBaseUrl), options => options.BrandBaseUrl)
        .ValidateSetting(nameof(BlogOptions.CatalogueAdminUrl), "url",
            options => BlogOptions.IsHttpsAddress(options.CatalogueAdminUrl), HttpsAddressRule)
        .ValidateSetting(nameof(BlogOptions.MarketingBaseUrl), "url",
            options => BlogOptions.IsHttpsAddress(options.MarketingBaseUrl), HttpsAddressRule)
        .ValidateSetting(nameof(BlogOptions.DeskBaseUrl), "url",
            options => string.IsNullOrWhiteSpace(options.DeskBaseUrl)
                || EditorialImageWorker.DeskOrigin(options.DeskBaseUrl) is not null,
            "must be an HTTPS origin: scheme, host and an optional port")
        .ValidateSetting(nameof(BlogOptions.TrustedOrigins), "origin",
            options => options.TrustedOrigins.All(BlogOptions.IsHttpsOrigin),
            "each entry must be an HTTPS origin: scheme, host and an optional port, with no path or trailing slash");

    /// <summary>Adds the rule that an address setting is unset or an absolute HTTP(S) address.</summary>
    private static OptionsBuilder<T> ValidateAddress<T>(
        this OptionsBuilder<T> settings,
        string setting,
        Func<T, string?> address)
        where T : class =>
        settings.ValidateSetting(setting, "url", options => BlogOptions.IsAddress(address(options)),
            "must be an absolute http or https address without credentials");

    /// <summary>Registers blob-backed media, image processing and editorial image adapters.</summary>
    private static WebApplicationBuilder AddMedia(this WebApplicationBuilder builder)
    {
        var contentRoot = builder.Environment.ContentRootPath;
        // Resolve late so test-host configuration overrides continue to win.
        builder.Services.AddSingleton<IBlobRepository>(provider =>
        {
            var dataRoot = provider.GetRequiredService<IOptions<BlogOptions>>().Value.DataRoot;
            var root = Path.IsPathRooted(dataRoot) ? dataRoot : Path.Combine(contentRoot, dataRoot);
            return new LocalFileBlobRepository(Path.Combine(root, "blobs"));
        });
        builder.Services.AddImageProcessing(options =>
        {
            options.MaxInputBytes = MediaBounds.MaxBytes;
            options.MaxPixels = MediaBounds.MaxPixels;
            options.MaxOutputDimension = MediaBounds.MaxDimension;
        });
        builder.Services.AddHttpContextAccessor();
        builder.Services.AddHttpClient(
            EditorialImageWorker.ClientName,
            client => client.Timeout = EditorialImageWorker.RemovalDeadline)
            .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler
            {
                AllowAutoRedirect = false,
                UseCookies = false,
            })
            .AddOwnCredentials((options, configuration) =>
                options.Resource = EditorialImageWorker.DeskOrigin(configuration["Blog:DeskBaseUrl"])?.AbsoluteUri);
        builder.Services.AddScoped<IEditorialImageWorker, EditorialImageWorker>();
        builder.Services.AddScoped<IMediaEditingService, MediaEditingService>();
        builder.AddEditorialFiles();
        return builder;
    }

    /// <summary>Holds the root URL of the WoD Files instance Editorial stores its media in; unset, media stay in the
    /// local blob folder.</summary>
    private const string FilesBaseUrlKey = "Files:BaseUrl";

    /// <summary>Registers the media store: WoD Files over HTTP when <see cref="FilesBaseUrlKey"/> is set, by tokens of
    /// Editorial's own Identity client (a person's exchanged within their BFF session, Editorial's own otherwise), else
    /// the local blob folder. Both read at resolve time, so a test host's settings decide.</summary>
    private static WebApplicationBuilder AddEditorialFiles(this WebApplicationBuilder builder)
    {
        builder.Services.AddValidatedSettings<FilesAddressSettings>(builder.Configuration, "Files",
            files => files.ValidateAddress(nameof(FilesAddressSettings.BaseUrl), options => options.BaseUrl));
        builder.Services.AddFilesClient(_ => { });
        builder.Services.AddOptions<FilesClientOptions>().Configure<IConfiguration>((files, configuration) =>
        {
            if (configuration[FilesBaseUrlKey] is not { Length: > 0 } url)
                return;
            files.BaseAddress = new Uri(url);
            if (!Uri.TryCreate(configuration["Identity:Client:Authority"], UriKind.Absolute, out var authority))
                return;
            files.Identity = new FilesClientIdentityOptions
            {
                TokenEndpoint = new Uri($"{authority.AbsoluteUri.TrimEnd('/')}/connect/token"),
                ClientId = configuration["Identity:Client:ClientId"] ?? string.Empty,
                ClientSecret = configuration["Identity:Client:ClientSecret"] ?? string.Empty,
            };
        });
        builder.Services.AddScoped<MediaRenditions>();
        builder.Services.AddScoped<MediaStore>();
        builder.Services.AddScoped<FilesMediaStore>();
        builder.Services.AddScoped<FilesMediaBackfill>();
        builder.Services.AddScoped<IMediaStore>(provider => UsesFiles(provider)
            ? provider.GetRequiredService<FilesMediaStore>()
            : provider.GetRequiredService<MediaStore>());
        return builder;
    }

    /// <summary>Holds what Editorial checks of section <c>Files</c> before startup uses it.</summary>
    private sealed class FilesAddressSettings
    {
        /// <summary>The root address of WoD Files; unset keeps media in the local blob folder.</summary>
        public string? BaseUrl { get; set; }
    }

    /// <summary>Tells whether this run stores media in WoD Files.</summary>
    private static bool UsesFiles(IServiceProvider provider) =>
        provider.GetRequiredService<IConfiguration>()[FilesBaseUrlKey] is { Length: > 0 };

    /// <summary>Fills the file ids the migration made; an unreachable Files leaves those files on local bytes, never
    /// the boot.</summary>
    private static async Task BackfillFileIdsAsync(this IServiceProvider services, ILogger logger)
    {
        try
        {
            await services.GetRequiredService<FilesMediaBackfill>().RunAsync(CancellationToken.None);
        }
        catch (Exception exception) when (exception is HttpRequestException
            or TaskCanceledException
            or InvalidOperationException)
        {
            logger.LogWarning(
                exception,
                "Editorial's file ids stay unfilled: WoD Files could not be reached at boot.");
        }
    }

    /// <summary>Takes over what the release before renamed after <c>migrate</c>; a failure stops no boot.</summary>
    private static async Task AdoptEarlierRenamesAsync(this IServiceProvider services, ILogger logger)
    {
        try
        {
            var adopted = await services.GetRequiredService<IBlogRepository>()
                .AdoptEarlierRenamesAsync(CancellationToken.None);
            if (adopted > 0)
                logger.LogInformation(
                    "Took over {Count} addresses and links of stories the release before renamed.",
                    adopted);
        }
        // EF wraps a lock another save holds too long.
        catch (Exception exception) when (exception is DbException
            or InvalidOperationException { InnerException: DbException })
        {
            logger.LogWarning(
                exception,
                "Renames the release before made were not taken over; the next start tries again.");
        }
    }

    /// <summary>Registers catalogue publication settings and the catalogue feed client.</summary>
    private static WebApplicationBuilder AddCatalogue(this WebApplicationBuilder builder)
    {
        builder.Services.AddSingleton(provider => new PublicationSiteOptions
        {
            CatalogueAdminUrl = provider.GetRequiredService<IOptions<BlogOptions>>().Value.CatalogueAdminUrl,
        });
        builder.Services.AddHttpClient<ICatalogueFeed, CatalogueFeed>(
            client => client.Timeout = TimeSpan.FromSeconds(8));
        return builder;
    }

    /// <summary>Registers the canonical brand kit client.</summary>
    private static WebApplicationBuilder AddBrand(this WebApplicationBuilder builder)
    {
        builder.Services.AddHttpClient<IBrandKit, BrandKit>(client => client.Timeout = TimeSpan.FromSeconds(5));
        builder.Services.AddMemoryCache();
        return builder;
    }

    /// <summary>Registers the public and preview site services.</summary>
    private static WebApplicationBuilder AddSites(this WebApplicationBuilder builder)
    {
        builder.Services.AddScoped<SiteService>();
        builder.Services.AddScoped<PublicationSiteService>();
        builder.Services.AddScoped<SitemapService>();
        builder.Services.AddSingleton<SiteExportGate>();
        return builder;
    }

    /// <summary>Registers the mediator against the Infrastructure assembly, which holds the handlers; a save that lost
    /// a race as the 409 Editorial has always answered it; and Editorial's error statuses for the problem
    /// factory.</summary>
    private static WebApplicationBuilder AddMediator(this WebApplicationBuilder builder)
    {
        var handlers = typeof(InfrastructureAssembly).Assembly;
        builder.Services
            .AddMediator(handlers)
            .AddFluentValidatorsFromAssemblies(handlers)
            .AddMediatorValidatingInterceptor();

        // Registered after the mediator's mapping, so it wins over the SDK's data rule for the same exceptions.
        builder.Services.AddExceptionMappingRule<BlogSaveRaceExceptionRule>();
        builder.Services.AddSingleton<IErrorHttpStatusCodeMapper, BlogErrorHttpStatusCodeMapper>();
        return builder;
    }

    /// <summary>Registers the public runtime settings the SPA reads at startup: the Ocharo app and site
    /// addresses.</summary>
    private static WebApplicationBuilder AddRuntimeConfig(this WebApplicationBuilder builder)
    {
        // Every address is optional, and a malformed one is left out rather than failing the host over a menu link.
        builder.Services.AddValidatedSettings<OcharoAppsSettings>(
            builder.Configuration,
            OcharoAppsSettings.SectionName,
            _ => { });
        return builder;
    }

    /// <summary>Warns once about each configured app address the runtime config leaves out.</summary>
    private static void WarnAboutRejectedRuntimeConfig(this WebApplication app)
    {
        var rejected = app.Services.GetRequiredService<OcharoAppsSettings>().RejectedSettings();
        if (rejected.Count > 0)
            app.Logger.LogWarning(
                "Runtime config leaves out {Settings}: each must be a plain HTTPS address.",
                string.Join(", ", rejected));
    }

    /// <summary>Registers the controllers with the SDK wire JSON, and reads a text no service can store.</summary>
    private static WebApplicationBuilder AddControllers(this WebApplicationBuilder builder)
    {
        builder.Services.AddControllersWithSdkJson()
            .AddJsonOptions(json => json.JsonSerializerOptions.Converters.Add(new SentTextJsonConverter()));
        return builder;
    }

    /// <summary>Fills Files ids and seeds an empty blog before requests are accepted; both skip while the SQLite store
    /// waits for its import.</summary>
    private static async Task<WebApplication> InitializeBlogAsync(this WebApplication app)
    {
        // The host validates settings only as it starts: a wrong one must refuse before Files and the seed use it.
        if (app.Services.GetService<IAsyncStartupValidator>() is { } settings)
            await settings.ValidateAsync(app.Lifetime.ApplicationStopping);
        using var scope = app.Services.CreateScope();
        if (UsesFiles(scope.ServiceProvider))
            await scope.ServiceProvider.BackfillFileIdsAsync(app.Logger);
        await scope.ServiceProvider.AdoptEarlierRenamesAsync(app.Logger);
        await scope.ServiceProvider.GetRequiredService<BlogSeeder>()
            .SeedIfEmptyAsync(app.Environment.ContentRootPath, CancellationToken.None);
        return app;
    }

    /// <summary>Configures the problem-details boundary, then the SDK pipeline with Editorial's boundary after
    /// routing.</summary>
    private static WebApplication UsePipeline(this WebApplication app)
    {
        // Outermost: every error status, MVC error result and thrown exception leaves as a problem document.
        app.UseHttpProblemDetails();
        // Forwarded headers, secure headers and compression, the Studio's files before routing; then the pending
        // import, Editorial's response headers and cross-origin write check, sign-in and access, ahead of the
        // endpoints.
        app.UseApiDefaults(pipeline => pipeline.UseEditorialBoundary());
        return app;
    }

    /// <summary>Configures the visitor's network, the pending-import refusal, the boundary and access.</summary>
    private static void UseEditorialBoundary(this IApplicationBuilder pipeline)
    {
        pipeline.UseMiddleware<VisitorNetworkMiddleware>();
        pipeline.UseMiddleware<SqliteImportPendingMiddleware>();
        pipeline.UseMiddleware<EditorialHttpBoundaryMiddleware>();
        pipeline.UseAccess();
    }

    /// <summary>Configures controller, status and Identity endpoints.</summary>
    private static WebApplication MapEndpoints(this WebApplication app)
    {
        app.WarnAboutRejectedRuntimeConfig();
        app.MapControllers();
        app.MapIdentityBffEndpoints();
        if (!string.IsNullOrEmpty(app.Configuration[EditorialAccess.SignalUrlKey]))
            app.MapIdentitySignals(EditorialAccess.SignalPath);
        app.MapGet("/api/system/status", async (ISender sender, CancellationToken cancellationToken) =>
        {
            var version = typeof(HostConfiguration).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()
                ?.InformationalVersion ?? "dev";
            var result = await sender.SendAsync(new GetSystemStatusQuery(version), cancellationToken);

            return result.Match<IResult>(success => Results.Ok(success.Data), failure => throw failure.Error.ToException());
        });
        return app;
    }
}
