using OcharoMarketing.Api.Import;
using WoD.Sdk.Beta.Be.Data;
using WoD.Sdk.Beta.Be.Identity.Bff;
using WoD.Sdk.Beta.Be.Meta;
using WoD.Sdk.Beta.Be.Web.ProblemDetails;

namespace OcharoMarketing.Api.Configurations;

/// <summary>Extends the host builder and the web application for startup wiring.</summary>
public static partial class HostConfiguration
{
    /// <summary>Configures the application builder (services).</summary>
    public static WebApplicationBuilder Configure(this WebApplicationBuilder builder)
    {
        // First, as it loads the target's and the local settings file, which the registrations below read.
        builder.AddApiDefaults(options =>
        {
            options.ServiceName = "ocharo-marketing";
            options.EnableOtlpExporters = false;
            options.EnableHttpsRedirection = !builder.Environment.IsDevelopment();
            options.SpaHosting = _ => { };
            // Behind the TLS ingress, the same-origin write check and the BFF need the forwarded scheme.
            options.TrustProxiesFrom(builder.Configuration.GetSection("Deployment"));
        });

        builder
            .AddSettings()
            .AddPostgresDatabase()
            .AddImportGate()
            .AddAccess()
            .AddBlobStorage()
            .AddAssetStorage()
            .AddCards()
            .AddMarketing()
            .AddInquiries()
            .AddOperations()
            .AddDelivery()
            .AddAutomation()
            .AddSourceAnalysis()
            .AddOpenAi()
            .AddGemini()
            .AddTelegram()
            .AddX()
            .AddInstagram()
            .AddWhatsApp()
            .AddMediator()
            .AddRuntimeConfig()
            .AddControllers();

        return builder;
    }

    /// <summary>Runs startup tasks, then configures middleware and endpoints.</summary>
    public static async Task<WebApplication> ConfigureAsync(this WebApplication app)
    {
        app.WarnAboutRejectedRuntimeConfig();
        // A local run applies the migration sets; a deployed boot only checks the levels the migrate step brought.
        await app.Services.MigrateBespokeOnStartupAsync(app.Lifetime.ApplicationStopping);
        app.WarnAboutPendingImport();

        // Outermost: every error status, MVC error result and thrown exception leaves as a ProblemDetails document.
        app.UseHttpProblemDetails();

        // Marketing's own steps run after routing and before the rate limiter, which counts the public enquiries.
        app.UseApiDefaults(pipeline => pipeline.UseMarketingBoundary().UseImportGate().UseAccess());

        app.MapControllers();
        app.MapIdentityBffEndpoints();
        app.MapSystemStatus();
        return app;
    }

    /// <summary>Adds the <c>import-sqlite [--dry-run]</c> verb, which copies an earlier SQLite store once.</summary>
    /// <param name="verbs">The service host's verbs.</param>
    public static ServiceVerbs AddMarketingVerbs(this ServiceVerbs verbs)
    {
        ArgumentNullException.ThrowIfNull(verbs);
        return verbs.AddHostVerb(ImportSqliteCommand.Name, (services, verb, ct) =>
            ImportSqliteCommand.RunAsync(services, verb.Arguments, verb.Output, verb.Error, ct));
    }
}
