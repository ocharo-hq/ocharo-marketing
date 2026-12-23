using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using OcharoMarketing.Application.Assets.Models;
using OcharoMarketing.Application.Assets.Repositories;
using OcharoMarketing.Application.Assets.Services;
using OcharoMarketing.Application.Core;
using OcharoMarketing.Application.Core.Errors;
using OcharoMarketing.Application.Core.Models;
using OcharoMarketing.Application.Core.Repositories;
using OcharoMarketing.Application.Products.Models;
using OcharoMarketing.Infrastructure.Import;
using WoD.Sdk.Beta.Be.Foundation.Errors;

namespace OcharoMarketing.Infrastructure.Core.BackgroundServices;

/// <summary>Runs, at startup, the import of the reviewed source bundle, each asset once.</summary>
/// <remarks>An unreachable WoD Files leaves the missing assets for the next boot; it never stops this one.</remarks>
public sealed partial class SeedImportBackgroundService(
    IServiceProvider services,
    IHostEnvironment environment,
    SqliteImportGate importGate,
    ILogger<SeedImportBackgroundService> logger) : IHostedService
{
    private const string Folder = "SeedData";
    private const string BundleName = "workspace-seed.json";

    /// <inheritdoc />
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        // The import copies only into an empty schema, so nothing is seeded before it.
        if (importGate.IsPending)
        {
            LogSeedWaiting(importGate.SourcePath);
            return;
        }

        using var scope = services.CreateScope();
        var path = Path.Combine(environment.ContentRootPath, Folder, BundleName);
        if (!File.Exists(path)) path = Path.Combine(AppContext.BaseDirectory, Folder, BundleName);
        using var source = JsonDocument.Parse(await File.ReadAllTextAsync(path));
        var brand = source.RootElement.GetProperty("brand").Deserialize<BrandModel>(MarketingJson.Options)!;
        var products = source.RootElement.GetProperty("products").Deserialize<ProductModel[]>(MarketingJson.Options)!;

        await ImportAssetsAsync(
            scope.ServiceProvider,
            Path.GetFullPath(Path.GetDirectoryName(path)!),
            source.RootElement.GetProperty("assets"));
        await scope.ServiceProvider.GetRequiredService<IMarketingRepository>()
            .SeedAsync(brand, products, CancellationToken.None);
    }

    /// <inheritdoc />
    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    /// <summary>Stores the bundle's assets the workspace lacks; stops at the first WoD Files cannot take.</summary>
    private async Task ImportAssetsAsync(IServiceProvider provider, string root, JsonElement entries)
    {
        var stored = provider.GetRequiredService<IAssetRepository>();
        var assets = provider.GetRequiredService<IAssetService>();
        foreach (var entry in entries.EnumerateArray())
        {
            var asset = entry.Deserialize<AssetModel>(MarketingJson.Options)!;
            if (await stored.FindAssetAsync(asset.Id, CancellationToken.None) is not null) continue;

            var path = Path.GetFullPath(Path.Combine(root, entry.GetProperty("relativePath").GetString()!));
            if (!path.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.Ordinal))
                throw new InvalidOperationException("Seed assets must remain within their import bundle.");
            try
            {
                await assets.SaveAsync(
                    await File.ReadAllBytesAsync(path),
                    asset.FileName,
                    asset.Provenance,
                    asset.Role,
                    CancellationToken.None,
                    asset.Id);
            }
            catch (AppException exception) when (MarketingErrors.IsUpstreamFailure(exception.Error))
            {
                LogSeedAssetsWaiting(exception.Message);
                return;
            }
        }
    }

    [LoggerMessage(EventId = 2511, Level = LogLevel.Information,
        Message = "Marketing's seed waits for import-sqlite to import {Store}")]
    private partial void LogSeedWaiting(string store);

    [LoggerMessage(EventId = 2512, Level = LogLevel.Warning,
        Message = "Marketing's seed assets wait for the next boot: {Reason}")]
    private partial void LogSeedAssetsWaiting(string reason);
}
