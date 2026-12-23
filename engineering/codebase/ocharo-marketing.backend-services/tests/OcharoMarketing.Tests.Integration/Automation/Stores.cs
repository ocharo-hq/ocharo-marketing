using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using AwesomeAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using OcharoMarketing.Application.Cards.Services;
using OcharoMarketing.Infrastructure.Assets.Services;
using OcharoMarketing.Infrastructure.Automation.Services;
using OcharoMarketing.Infrastructure.Posts.Services;
using OcharoMarketing.Persistence;
using OcharoMarketing.Persistence.Assets.Repositories;
using OcharoMarketing.Persistence.Automation.Repositories;
using OcharoMarketing.Persistence.Core.Repositories;
using OcharoMarketing.Persistence.Posts.Repositories;
using OcharoMarketing.Persistence.Products.Repositories;
using WoD.Sdk.Beta.Be.Storage.FileSystem;
using Xunit;

namespace OcharoMarketing.Tests.Integration.Automation;

/// <summary>The repositories over one context, and the services tests build on them.</summary>
internal sealed class Stores(OcharoMarketingDbContext db)
{
    public MarketingRepository Workspace { get; } = new(db);
    public AssetRepository Assets { get; } = new(db);
    public PostRepository Posts { get; } = new(db);
    public ProductRepository Products { get; } = new(db);
    public AutomationRepository Automation { get; } = new(db);

    public MarketingService Marketing(LocalAssetService assets, ICardRenderingService cards) =>
        new(Posts, Products, Assets, assets, cards, TimeProvider.System);

    public AutomationService Automate(MarketingService marketing, ICardRenderingService cards) =>
        new(Automation, Posts, Products, Workspace, marketing, cards, TimeProvider.System);
}
