using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;
using OcharoMarketing.Application.Assets.Services;
using OcharoMarketing.Application.Cards.Commands;
using OcharoMarketing.Application.Cards.Models;
using OcharoMarketing.Application.Generations.Services;
using OcharoMarketing.Application.Products.Models;
using OcharoMarketing.Application.Products.Repositories;
using OcharoMarketing.Domain.Core.Enums;
using OcharoMarketing.Domain.Generations.Enums;
using OcharoMarketing.Domain.Products.Enums;
using OcharoMarketing.Tests.Support.Core;
using OcharoMarketing.Tests.Support;
using WoD.Sdk.Beta.Be.Mediator;
using Xunit;
using static OcharoMarketing.Tests.Support.MarketingTestIdentity;

namespace OcharoMarketing.Tests.E2E.Cards;

/// <summary>What the host answers for cards: the missing renderer, a refusal's own reason, and a queued job.</summary>
public sealed class CardRoutesTests
{
    [Fact]
    public async Task Renderer_ShouldSayRenderingIsUnavailable_WhenTheHostHasNoBrowser()
    {
        await using var host = await WithoutBrowserAsync();
        using var client = await SignedIn(host.Factory, Viewer);

        var status = await client.GetFromJsonAsync<JsonElement>("/api/marketing/cards/renderer");

        status.GetProperty("isAvailable").GetBoolean().Should().BeFalse();
        status.GetProperty("message").GetString().Should().Contain("no working browser");
    }

    [Fact]
    public async Task Preview_ShouldNameTheMissingFabric_WhenThePresetNeedsOne()
    {
        await using var host = await WithoutBrowserAsync();
        using var client = await SignedIn(host.Factory, Owner);

        using var response = await client.PostAsJsonAsync("/api/marketing/cards/preview", Card("t01-fabric-right"));

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>();
        problem.GetProperty("title").GetString().Should().Be("Invalid composition");
        problem.GetProperty("detail").GetString().Should().Contain("matching fabric image");
    }

    [Fact]
    public async Task Host_ShouldQueueACardThroughTheMediator()
    {
        await using var host = await WithoutBrowserAsync();
        using var scope = host.Factory.Services.CreateScope();
        // No requester: a stand-in member is no account of the test database's Identity.
        var command = new CardRenderCommand
        {
            Input = new CardInput("nimcha", "t02-bone", "Nimcha", "", LocaleType.Uz, null, 1, 0, 0),
            WriteOperation = WriteOperations.New(),
        };

        var result = await scope.ServiceProvider.GetRequiredService<ISender>().SendAsync(command, default);

        var job = result.Match(ok => ok.Data, fail => throw new InvalidOperationException(fail.Error.Message));
        job.Kind.Should().Be(GenerationJobType.Card);
        job.Status.Should().Be(GenerationJobStatus.Queued);
        scope.ServiceProvider.GetRequiredService<IImageGenerationService>().Should().NotBeNull();
        scope.ServiceProvider.GetRequiredService<ITextAssistanceService>().Should().NotBeNull();
    }

    private static object Card(string presetId) =>
        new { productId = "nimcha", presetId, title = "Nimcha", locale = "uz" };

    private static async Task<MarketingHost> WithoutBrowserAsync()
    {
        var host = await MarketingHost.CreateAsync(new Dictionary<string, string?>
        {
            ["Cards:ExecutablePath"] = Path.Combine(Path.GetTempPath(), "ocharo-no-browser", "chromium"),
        });
        using var scope = host.Factory.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<IAssetService>().SaveAsync(
            CardFixtures.Image(true).Bytes,
            "front.png",
            "Test front",
            "front",
            default,
            "front");
        await scope.ServiceProvider.GetRequiredService<IProductRepository>().UpsertProductAsync(
            new ProductModel(
                "nimcha", "Nimcha", "Vest", "", "", "front", ["front"], [], null, "UZS", "review", "test", []),
            ProductSourceType.Catalogue,
            default);

        return host;
    }
}
