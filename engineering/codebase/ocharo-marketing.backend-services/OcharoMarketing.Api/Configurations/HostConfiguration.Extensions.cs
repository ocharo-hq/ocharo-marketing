using System.Reflection;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Npgsql;
using OcharoMarketing.Api.Core;
using OcharoMarketing.Api.Core.Errors;
using OcharoMarketing.Api.Core.Json;
using OcharoMarketing.Api.Import;
using OcharoMarketing.Api.Inquiries.RateLimits;
using OcharoMarketing.Application.Assets.Repositories;
using OcharoMarketing.Application.Assets.Services;
using OcharoMarketing.Application.Automation.Repositories;
using OcharoMarketing.Application.Cards.Brokers;
using OcharoMarketing.Application.Cards.Services;
using OcharoMarketing.Application.Core.Repositories;
using OcharoMarketing.Application.Deliveries.Repositories;
using OcharoMarketing.Application.Generations.Repositories;
using OcharoMarketing.Application.Generations.Services;
using OcharoMarketing.Application.Inquiries.Repositories;
using OcharoMarketing.Application.Inquiries.Services;
using OcharoMarketing.Application.Operations.Repositories;
using OcharoMarketing.Application.Posts.Repositories;
using OcharoMarketing.Application.Products.Repositories;
using OcharoMarketing.Application.Providers;
using OcharoMarketing.Application.Scanning.Repositories;
using OcharoMarketing.Application.Scanning.Services;
using OcharoMarketing.Application.SystemStatus.Queries;
using OcharoMarketing.Infrastructure;
using OcharoMarketing.Infrastructure.Assets.BackgroundServices;
using OcharoMarketing.Infrastructure.Assets.Services;
using OcharoMarketing.Infrastructure.Automation.Services;
using OcharoMarketing.Infrastructure.Cards.Brokers;
using OcharoMarketing.Infrastructure.Cards.Services;
using OcharoMarketing.Infrastructure.Cards.Settings;
using OcharoMarketing.Infrastructure.Core;
using OcharoMarketing.Infrastructure.Core.BackgroundServices;
using OcharoMarketing.Infrastructure.Deliveries.BackgroundServices;
using OcharoMarketing.Infrastructure.Deliveries.Services;
using OcharoMarketing.Infrastructure.Deliveries.Settings;
using OcharoMarketing.Infrastructure.Generations.BackgroundServices;
using OcharoMarketing.Infrastructure.Generations.Services;
using OcharoMarketing.Infrastructure.Import;
using OcharoMarketing.Infrastructure.Inquiries.Services;
using OcharoMarketing.Infrastructure.Operations.Services;
using OcharoMarketing.Infrastructure.Posts.Services;
using OcharoMarketing.Infrastructure.Providers;
using OcharoMarketing.Infrastructure.Providers.Brokers;
using OcharoMarketing.Infrastructure.RuntimeConfig.Settings;
using OcharoMarketing.Infrastructure.Scanning.BackgroundServices;
using OcharoMarketing.Infrastructure.Scanning.Services;
using OcharoMarketing.Persistence;
using OcharoMarketing.Persistence.Assets.Repositories;
using OcharoMarketing.Persistence.Automation.Repositories;
using OcharoMarketing.Persistence.Core.Repositories;
using OcharoMarketing.Persistence.Deliveries.Repositories;
using OcharoMarketing.Persistence.Generations.Repositories;
using OcharoMarketing.Persistence.Import;
using OcharoMarketing.Persistence.Inquiries.Repositories;
using OcharoMarketing.Persistence.Operations.Repositories;
using OcharoMarketing.Persistence.Posts.Repositories;
using OcharoMarketing.Persistence.Products.Repositories;
using OcharoMarketing.Persistence.Scanning.Repositories;
using WoD.Sdk.Beta.Be.Data.Abstractions;
using WoD.Sdk.Beta.Be.Data.EntityFrameworkCore;
using WoD.Sdk.Beta.Be.Data.EntityFrameworkCore.Postgres;
using WoD.Sdk.Beta.Be.Data.Migrations.Bespoke;
using WoD.Sdk.Beta.Be.Files.Client;
using WoD.Sdk.Beta.Be.Foundation.Configuration.ConfigCheck;
using WoD.Sdk.Beta.Be.Foundation.Errors;
using WoD.Sdk.Beta.Be.Foundation.Options;
using WoD.Sdk.Beta.Be.Foundation.Validation;
using WoD.Sdk.Beta.Be.Jobs.Core;
using WoD.Sdk.Beta.Be.Jobs.Core.PersonOperations;
using WoD.Sdk.Beta.Be.Mediator;
using WoD.Sdk.Beta.Be.Mediator.Validation;
using WoD.Sdk.Beta.Be.Observability.HealthChecks;
using WoD.Sdk.Beta.Be.Storage.FileSystem;
using WoD.Sdk.Beta.Be.Web.ErrorMapping;
using WoD.Sdk.Beta.Be.Web.ExceptionHandling.Factories;
using WoD.Sdk.Beta.Be.Web.Json;
using WoD.Sdk.Beta.Be.Web.ProblemDetails;

namespace OcharoMarketing.Api.Configurations;

public static partial class HostConfiguration
{
    /// <summary>Registers the <c>Marketing</c> settings; an invalid value or an unknown key stops the boot.</summary>
    private static WebApplicationBuilder AddSettings(this WebApplicationBuilder builder)
    {
        var allowsHttp = builder.Environment.IsDevelopment();
        var origin = allowsHttp ? "must be an absolute http(s) address" : "must be an absolute HTTPS address";
        builder.Services.AddValidatedSettings<MarketingOptions>(
            builder.Configuration, MarketingOptions.SectionName, rules => rules
            .ValidateSetting(nameof(MarketingOptions.DataDirectory), "required",
                options => !string.IsNullOrWhiteSpace(options.DataDirectory), "must name the data folder")
            .ValidateSetting(nameof(MarketingOptions.MaximumAssetBytes), "range",
                options => options.MaximumAssetBytes > 0, "must be above zero")
            .ValidateSetting(nameof(MarketingOptions.MaximumMetricReadsPerHour), "range",
                options => options.MaximumMetricReadsPerHour is >= 0 and <= 100, "must be from 0 to 100")
            .ValidateSetting(nameof(MarketingOptions.MetricRefreshCooldownSeconds), "range",
                options => options.MetricRefreshCooldownSeconds >= 1, "must be at least 1")
            .ValidateSetting(nameof(MarketingOptions.CatalogueBaseUrl), "url",
                options => IsOrigin(options.CatalogueBaseUrl, allowsHttp), origin)
            .ValidateSetting(nameof(MarketingOptions.BlogBaseUrl), "url",
                options => IsOrigin(options.BlogBaseUrl, allowsHttp), origin));
        builder.Services.AddValidatedSettings<PublicationSettings>(
            builder.Configuration, PublicationSettings.SectionName, rules => rules
            .ValidateSetting(nameof(PublicationSettings.MaximumLateness), "range",
                options => options.MaximumLateness > TimeSpan.Zero, "must be above zero")
            .ValidateSetting(nameof(PublicationSettings.MaximumAttempts), "range",
                options => options.MaximumAttempts >= 1, "must be at least 1")
            .ValidateSetting(nameof(PublicationSettings.RetryDelay), "range",
                options => options.RetryDelay > TimeSpan.Zero, "must be above zero")
            .ValidateSetting(nameof(PublicationSettings.ClaimLease), "range",
                options => options.ClaimLease > ProviderTimeout, "must be above a provider call's 5 minutes")
            .ValidateSetting(nameof(PublicationSettings.ShutdownGrace), "range",
                options => options.ShutdownGrace >= TimeSpan.Zero && options.ShutdownGrace < HostShutdown,
                "must be from zero to below the host's 30 seconds"));
        builder.Services.AddSettingsRoot(MarketingOptions.SectionName);
        return builder;
    }

    /// <summary>Tells whether an optional origin is unset or an absolute address of an allowed scheme.</summary>
    private static bool IsOrigin(string? value, bool allowsHttp) =>
        string.IsNullOrWhiteSpace(value)
        || Uri.TryCreate(value, UriKind.Absolute, out var uri)
            && (uri.Scheme == Uri.UriSchemeHttps || allowsHttp && uri.Scheme == Uri.UriSchemeHttp);

    /// <summary>The longest one provider call may take.</summary>
    private static readonly TimeSpan ProviderTimeout = TimeSpan.FromMinutes(5);

    /// <summary>How long a stopping host waits for its background services: the framework's default.</summary>
    private static readonly TimeSpan HostShutdown = TimeSpan.FromSeconds(30);

    /// <summary>Holds the variable the be sdk reads Marketing's PostgreSQL connection from first.</summary>
    private const string ConnectionVariable = "DB_CONNECTION";

    /// <summary>Holds the settings key of Marketing's PostgreSQL connection, read when the variable is unset.</summary>
    private const string ConnectionKey = "DatabaseSettings:ConnectionString";

    /// <summary>Names the connection string of the SQLite store an earlier release kept.</summary>
    private const string SqliteStoreKey = "ConnectionStrings:OcharoMarketing";

    /// <summary>Registers the product database: connection, context, migration set and the readiness check.</summary>
    /// <remarks>The connection resolves at first use, so a <c>migrate</c> run needs none.</remarks>
    private static WebApplicationBuilder AddPostgresDatabase(this WebApplicationBuilder builder)
    {
        builder.Services.AddSingleton(provider => new DatabaseSettings
        {
            ConnectionString = ConnectionString(provider.GetRequiredService<IConfiguration>())
                ?? throw new InvalidOperationException(
                    $"Set {ConnectionVariable} or {ConnectionKey} to Marketing's PostgreSQL database."),
        });
        builder.Services.AddNpgsqlDataSource();
        builder.Services.AddDataSourceConnectionFactory();
        builder.Services.AddDbContext<OcharoMarketingDbContext>((provider, options) => options
            .UseNpgsql(provider.GetRequiredService<NpgsqlDataSource>())
            .UseSnakeCaseNamingConvention());
        // The set's embedded SQL owns the `marketing` schema, beside Desk's and Identity's sets in the one database.
        builder.Services.AddDatabaseBespokeMigrationSet(
            MarketingSchema.MigrationSet, typeof(OcharoMarketingDbContext).Assembly, migrations =>
            {
                migrations.SchemaName = MarketingSchema.Name;
                migrations.SchemaOwner = MarketingSchema.Owner;
                migrations.Version = MigrationVersionMapper.ToVersion(typeof(HostConfiguration).Assembly);
                // The release is the build's numeric version: a local build's informational version reads `dev`.
                migrations.Release = typeof(OcharoMarketingDbContext).Assembly.GetName().Version?.ToString(3);
                // A job's requester keys into Identity's accounts, so apply waits for the level that publishes them.
                migrations.DependsOn(MarketingSchema.IdentitySet, MarketingSchema.IdentityLevel);
            });
        builder.Services.AddHealthChecks().AddDatabaseReadinessCheck<OcharoMarketingDbContext>();
        return builder;
    }

    /// <summary>Reads the connection string: <c>DB_CONNECTION</c>, else the settings; null when blank.</summary>
    internal static string? ConnectionString(IConfiguration configuration) =>
        configuration[ConnectionVariable] is { Length: > 0 } variable ? variable
        : configuration[ConnectionKey] is { Length: > 0 } value ? value
        : null;

    /// <summary>Registers the gate over an earlier SQLite store and the <c>import-sqlite</c> importer.</summary>
    private static WebApplicationBuilder AddImportGate(this WebApplicationBuilder builder)
    {
        builder.Services.TryAddSingleton(TimeProvider.System);
        builder.Services.AddSingleton(provider => new SqliteImportSource(SqliteStorePath(
            provider.GetRequiredService<IConfiguration>()[SqliteStoreKey],
            provider.GetRequiredService<MarketingOptions>().DataDirectory)));
        builder.Services.AddSingleton<SqliteImportGate>();
        builder.Services.AddSingleton<SqliteImporter>();
        return builder;
    }

    /// <summary>Resolves the SQLite store's full path: the connection string's file, else the data folder's.</summary>
    private static string SqliteStorePath(string? connectionString, string dataDirectory) =>
        Path.GetFullPath(connectionString is { Length: > 0 }
            && new SqliteConnectionStringBuilder(connectionString).DataSource is { Length: > 0 } file
                ? file
                : Path.Combine(dataDirectory, "marketing.db"));

    /// <summary>Configures the pending-import gate: data routes answer 503 while the SQLite store waits.</summary>
    private static IApplicationBuilder UseImportGate(this IApplicationBuilder app)
    {
        app.UseMiddleware<ImportPendingMiddleware>();
        return app;
    }

    /// <summary>Warns once at boot while the earlier release's SQLite store waits for <c>import-sqlite</c>.</summary>
    private static void WarnAboutPendingImport(this WebApplication app)
    {
        var gate = app.Services.GetRequiredService<SqliteImportGate>();
        if (gate.IsPending)
            app.Logger.LogWarning(
                "The SQLite store {Store} awaits import-sqlite; data routes answer 503 and workers wait until it runs.",
                gate.SourcePath);
    }

    /// <summary>Registers the local blob storage: every asset without WoD Files, else those made before it.</summary>
    private static WebApplicationBuilder AddBlobStorage(this WebApplicationBuilder builder)
    {
        var dataRoot = Path.GetFullPath(builder.Configuration["Marketing:DataDirectory"] ?? "App_Data");
        Directory.CreateDirectory(dataRoot);
        builder.Services.AddLocalBlobStorage(Path.Combine(dataRoot, "blobs"));
        return builder;
    }

    /// <summary>Holds the root URL of WoD Files; unset, assets and exports stay in the local blob folder.</summary>
    private const string FilesBaseUrlKey = "Files:BaseUrl";

    /// <summary>Registers the asset store: WoD Files when <see cref="FilesBaseUrlKey"/> is set, else local.</summary>
    private static WebApplicationBuilder AddAssetStorage(this WebApplicationBuilder builder)
    {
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
                TokenEndpoint = new Uri(authority, "connect/token"),
                ClientId = configuration["Identity:Client:ClientId"] ?? string.Empty,
                ClientSecret = configuration["Identity:Client:ClientSecret"] ?? string.Empty,
            };
        });
        builder.Services.AddScoped<IAssetRepository, AssetRepository>();
        builder.Services.AddScoped<LocalAssetService>();
        builder.Services.AddScoped<FilesAssetService>();
        builder.Services.AddScoped<FilesAssetBackfill>();
        builder.Services.AddScoped<IAssetService>(provider => UsesFiles(provider)
            ? provider.GetRequiredService<FilesAssetService>()
            : provider.GetRequiredService<LocalAssetService>());
        builder.Services.AddHostedService<FilesBackfillBackgroundService>();
        return builder;
    }

    /// <summary>Tells whether this run stores assets and draft exports in WoD Files.</summary>
    private static bool UsesFiles(IServiceProvider provider) =>
        provider.GetRequiredService<IConfiguration>()[FilesBaseUrlKey] is { Length: > 0 };

    /// <summary>Registers card-rendering settings, the browser adapter and rendering services.</summary>
    private static WebApplicationBuilder AddCards(this WebApplicationBuilder builder)
    {
        builder.Services.AddSingleton(provider => new CardRendererSettings(
            provider.GetRequiredService<IConfiguration>()["Cards:ExecutablePath"]));
        builder.Services.AddSingleton<IDocumentRenderingBroker, PlaywrightDocumentRenderingBroker>();
        builder.Services.AddSingleton<ICardRenderingService, HtmlCardRenderingService>();
        builder.Services.AddScoped<ICardService, CardService>();
        return builder;
    }

    /// <summary>Registers marketing records, orchestration, seed import and generation work.</summary>
    private static WebApplicationBuilder AddMarketing(this WebApplicationBuilder builder)
    {
        builder.Services.AddScoped<IWriteOperationRepository, WriteOperationRepository>();
        builder.Services.AddPeriodicJob<IWriteOperationRepository>(
            "marketing-write-operations",
            (operations, ct) => operations.DeleteExpiredAsync(ct),
            options => options.Interval = TimeSpan.FromDays(1));
        builder.Services.AddScoped<IMarketingRepository, MarketingRepository>();
        builder.Services.AddScoped<IProductRepository, ProductRepository>();
        builder.Services.AddScoped<IPostRepository, PostRepository>();
        builder.Services.AddScoped<IGenerationJobRepository, GenerationJobRepository>();
        builder.Services.AddScoped<MarketingService>();
        builder.Services.AddHostedService<SeedImportBackgroundService>();
        builder.Services.AddHostedService<EarlierRowsBackgroundService>();
        // A job stops when the person who asked for it loses access; signing out leaves it running.
        builder.Services.AddPersonOperations();
        builder.Services.AddHostedService<GenerationBackgroundService>();
        return builder;
    }

    /// <summary>Registers public inquiries, product verification and their request budget.</summary>
    private static WebApplicationBuilder AddInquiries(this WebApplicationBuilder builder)
    {
        // Holds the catalogue's product list, so a visitor's enquiry rarely waits for it.
        builder.Services.AddMemoryCache();
        builder.Services.AddScoped<IInquiryRepository, InquiryRepository>();
        builder.Services.AddScoped<IInquiryService, InquiryService>();
        builder.Services.AddHttpClient<IPublishedProductVerifier, PublishedProductVerifier>(
            client => client.Timeout = TimeSpan.FromSeconds(5));
        builder.Services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = 429;
            options.AddPolicy(InquiryRateLimitPolicy.Name, new InquiryRateLimitPolicy());
        });
        return builder;
    }

    /// <summary>Registers operational records, reporting and worker health.</summary>
    private static WebApplicationBuilder AddOperations(this WebApplicationBuilder builder)
    {
        builder.Services.AddScoped<IOperationsRepository, OperationsRepository>();
        builder.Services.AddScoped<OperationsService>();
        builder.Services.AddSingleton<WorkerHealthService>();
        return builder;
    }

    /// <summary>Registers delivery records, publishing policy, observations and publication work.</summary>
    private static WebApplicationBuilder AddDelivery(this WebApplicationBuilder builder)
    {
        builder.Services.AddScoped<IDeliveryRepository, DeliveryRepository>();
        builder.Services.AddScoped<DeliveryPolicy>();
        builder.Services.AddScoped<PublicationService>();
        builder.Services.AddScoped<MetricObservationService>();
        builder.Services.AddScoped<ReceiptReconciliationService>();
        builder.Services.AddHostedService<PublicationBackgroundService>();
        return builder;
    }

    /// <summary>Registers automation, the catalogue and story clients, and the periodic unattended pass.</summary>
    private static WebApplicationBuilder AddAutomation(this WebApplicationBuilder builder)
    {
        builder.Services.AddScoped<IAutomationRepository, AutomationRepository>();
        builder.Services.AddScoped<AutomationService>();
        builder.Services.AddScoped<AutomationRunner>();
        builder.Services.AddHttpClient<CatalogueSyncService>(client => client.Timeout = TimeSpan.FromSeconds(60));
        builder.Services.AddHttpClient<BlogStoryService>(client => client.Timeout = TimeSpan.FromSeconds(15));
        // A pass syncs the catalogue over HTTP and renders drafts; the worker health marks it stale after 11 minutes.
        builder.Services.AddPeriodicJob<AutomationRunner>(
            "marketing-automation", (runner, ct) => runner.RunScheduledAsync(ct),
            (options, root) =>
            {
                options.Interval = root.GetRequiredService<MarketingOptions>().AutomationInterval;
                options.PassTimeout = TimeSpan.FromMinutes(10);
            });
        return builder;
    }

    /// <summary>Registers source-analysis records and external marketing analysis.</summary>
    private static WebApplicationBuilder AddSourceAnalysis(this WebApplicationBuilder builder)
    {
        builder.Services.AddScoped<ISourceAnalysisRepository, SourceAnalysisRepository>();
        builder.Services.AddScoped<ISourceAnalysisService, SourceAnalysisService>();
        builder.Services.AddHostedService<SourceAnalysisRecoveryBackgroundService>();
        builder.Services.AddScoped<IExternalMarketingService, ExternalMarketingService>();
        builder.Services.AddScoped<ITextAssistanceService, TextAssistanceService>();
        builder.Services.AddScoped<IImageGenerationService, ImageGenerationService>();
        return builder;
    }

    /// <summary>Registers OpenAI settings, image generation and content assistance.</summary>
    private static WebApplicationBuilder AddOpenAi(this WebApplicationBuilder builder)
    {
        builder.Services.AddValidatedSettings<OpenAiProviderOptions>(
            builder.Configuration, "Providers:OpenAi", rules => rules.ValidateProvider());
        builder.AddProvider<OpenAiImageGenerationBroker>();
        builder.AddProvider<OpenAiContentAssistanceBroker>();
        builder.Services.AddTransient<IImageGenerationBroker>(
            provider => provider.GetRequiredService<OpenAiImageGenerationBroker>());
        builder.Services.AddTransient<IContentAssistanceBroker>(
            provider => provider.GetRequiredService<OpenAiContentAssistanceBroker>());
        return builder;
    }

    /// <summary>Registers Gemini settings and image generation.</summary>
    private static WebApplicationBuilder AddGemini(this WebApplicationBuilder builder)
    {
        builder.Services.AddValidatedSettings<GeminiProviderOptions>(
            builder.Configuration, "Providers:Gemini", rules => rules.ValidateProvider());
        builder.AddProvider<GeminiImageGenerationBroker>();
        builder.Services.AddTransient<IImageGenerationBroker>(
            provider => provider.GetRequiredService<GeminiImageGenerationBroker>());
        return builder;
    }

    /// <summary>Registers Telegram settings, account verification, publishing and receipt reconciliation.</summary>
    private static WebApplicationBuilder AddTelegram(this WebApplicationBuilder builder)
    {
        builder.Services.AddValidatedSettings<TelegramProviderOptions>(
            builder.Configuration, "Providers:Telegram", rules => rules.ValidateProvider());
        builder.AddProvider<TelegramAccountVerificationBroker>();
        builder.AddProvider<TelegramSocialPublishingBroker>();
        builder.Services.AddSingleton<IReceiptReconciliationBroker, TelegramReceiptReconciliationBroker>();
        builder.Services.AddTransient<IProviderVerificationBroker>(
            provider => provider.GetRequiredService<TelegramAccountVerificationBroker>());
        builder.Services.AddTransient<ISocialPublishingBroker>(
            provider => provider.GetRequiredService<TelegramSocialPublishingBroker>());
        return builder;
    }

    /// <summary>Registers X settings, account verification, publishing, metrics and receipt reconciliation.</summary>
    private static WebApplicationBuilder AddX(this WebApplicationBuilder builder)
    {
        builder.Services.AddValidatedSettings<XProviderOptions>(
            builder.Configuration, "Providers:X", rules => rules.ValidateProvider());
        builder.AddProvider<XAccountVerificationBroker>();
        builder.AddProvider<XSocialMetricsBroker>();
        builder.AddProvider<XReceiptReconciliationBroker>();
        builder.AddProvider<XSocialPublishingBroker>();
        builder.Services.AddTransient<IReceiptReconciliationBroker>(
            provider => provider.GetRequiredService<XReceiptReconciliationBroker>());
        builder.Services.AddTransient<IProviderVerificationBroker>(
            provider => provider.GetRequiredService<XAccountVerificationBroker>());
        builder.Services.AddTransient<ISocialMetricsBroker>(
            provider => provider.GetRequiredService<XSocialMetricsBroker>());
        builder.Services.AddTransient<ISocialPublishingBroker>(
            provider => provider.GetRequiredService<XSocialPublishingBroker>());
        return builder;
    }

    /// <summary>Registers Instagram settings and publishing.</summary>
    private static WebApplicationBuilder AddInstagram(this WebApplicationBuilder builder)
    {
        builder.Services.AddValidatedSettings<InstagramProviderOptions>(
            builder.Configuration, "Providers:Instagram", rules => rules.ValidateProvider());
        builder.AddProvider<InstagramSocialPublishingBroker>();
        builder.Services.AddTransient<ISocialPublishingBroker>(
            provider => provider.GetRequiredService<InstagramSocialPublishingBroker>());
        return builder;
    }

    /// <summary>Registers WhatsApp settings and publishing.</summary>
    private static WebApplicationBuilder AddWhatsApp(this WebApplicationBuilder builder)
    {
        builder.Services.AddValidatedSettings<WhatsAppProviderOptions>(
            builder.Configuration, "Providers:WhatsApp", rules => rules.ValidateProvider());
        builder.AddProvider<WhatsAppSocialPublishingBroker>();
        builder.Services.AddTransient<ISocialPublishingBroker>(
            provider => provider.GetRequiredService<WhatsAppSocialPublishingBroker>());
        return builder;
    }

    /// <summary>Registers a provider client that follows no redirect and leaves no address in logs or spans.</summary>
    private static WebApplicationBuilder AddProvider<T>(this WebApplicationBuilder builder) where T : class
    {
        builder.Services.AddHttpClient<T>(client => client.Timeout = ProviderTimeout)
            .RemoveAllLoggers()
            .ConfigurePrimaryHttpMessageHandler(ProviderHttpHandlerFactory.Create);
        return builder;
    }

    /// <summary>Registers the mediator; its interceptor turns a thrown failure into the request's failure.</summary>
    private static WebApplicationBuilder AddMediator(this WebApplicationBuilder builder)
    {
        var handlers = typeof(InfrastructureAssembly).Assembly;
        builder.Services
            .AddMediator(handlers)
            .AddFluentValidatorsFromAssemblies(handlers)
            .AddMediatorValidatingInterceptor();

        return builder;
    }

    /// <summary>Registers the public runtime settings the SPA reads at startup.</summary>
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

    /// <summary>Registers problem details and controllers on the SDK wire contract, with Marketing's titles.</summary>
    private static WebApplicationBuilder AddControllers(this WebApplicationBuilder builder)
    {
        builder.Services.AddHttpProblemDetails();
        builder.Services.AddSingleton<IErrorHttpStatusCodeMapper, MarketingErrorHttpStatusCodeMapper>();
        builder.Services.AddSingleton<IAppErrorProblemDetailsFactory, MarketingProblemDetailsFactory>();
        builder.Services.AddExceptionMappingRule<MarketingExceptionMappingRule>();
        builder.Services.AddControllersWithSdkJson().AddJsonOptions(
            options => options.JsonSerializerOptions.Converters.Add(new StorableTextJsonConverter()));
        builder.Services.PostConfigure<ApiBehaviorOptions>(ExplainUnreadBody);
        return builder;
    }

    /// <summary>Leaves only the reason in the answer to an unread body, not that its parameter is missing.</summary>
    private static void ExplainUnreadBody(ApiBehaviorOptions options)
    {
        var answer = options.InvalidModelStateResponseFactory;
        options.InvalidModelStateResponseFactory = context =>
        {
            if (context.ModelState.Keys.Any(key => key.StartsWith('$')))
                foreach (var body in context.ActionDescriptor.Parameters
                    .Where(parameter => parameter.BindingInfo?.BindingSource == BindingSource.Body))
                    context.ModelState.Remove(body.Name);
            return answer(context);
        };
    }

    /// <summary>Configures the request boundary: the response headers and the same-origin write check.</summary>
    private static IApplicationBuilder UseMarketingBoundary(this IApplicationBuilder app)
    {
        app.UseMiddleware<MarketingHttpBoundaryMiddleware>();
        return app;
    }

    /// <summary>Configures the anonymous service status the desk reads its version from.</summary>
    private static WebApplication MapSystemStatus(this WebApplication app)
    {
        app.MapGet("/api/system/status", async (ISender sender, CancellationToken cancellationToken) =>
        {
            var version = typeof(HostConfiguration).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()
                ?.InformationalVersion ?? "dev";
            var result = await sender.SendAsync(new SystemStatusGetQuery(version), cancellationToken);

            return result.Match<IResult>(
                success => Results.Ok(success.Data),
                failure => throw failure.Error.ToException());
        });
        return app;
    }
}
