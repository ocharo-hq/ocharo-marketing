using AwesomeAssertions;
using OcharoMarketing.Application.Products.Models;
using OcharoMarketing.Domain.Products.Enums;
using OcharoMarketing.Persistence.Products.Repositories;
using OcharoMarketing.Tests.Support;
using WoD.Sdk.Beta.Be.Foundation.Errors;
using Xunit;

namespace OcharoMarketing.Tests.Integration.Deliveries;

/// <summary>A post of a product the catalogue withdrew is not authorized for delivery.</summary>
public sealed class WithdrawnProductQueueTests : IAsyncLifetime
{
    private readonly DeliveryHarness harness = new();

    public Task InitializeAsync() => harness.InitializeAsync();
    public Task DisposeAsync() => harness.DisposeAsync();

    [Fact]
    public async Task Queue_ShouldRefuse_WhenTheCatalogueWithdrewTheProductAfterThePlan()
    {
        await using var db = harness.Database.NewContext();
        var products = new ProductRepository(db);
        await products.UpsertProductAsync(Nimcha, ProductSourceType.Catalogue, default);
        var plan = await harness.PlanAsync(db);
        await products.WithdrawAbsentAsync(ProductSourceType.Catalogue, [], harness.Clock.GetUtcNow(), default);

        var refused = await FluentActions.Awaiting(() => harness.QueueAsync(db, plan))
            .Should().ThrowExactlyAsync<AppException>();

        ErrorStatus.Of(refused.Which).Should().Be(409);
        refused.Which.Message.Should().StartWith("Nimcha vest was withdrawn from the catalogue on ");
        (await DeliveryHarness.Deliveries(db).FindOperationAsync(plan.Id, default)).Should().BeNull();
    }

    private static ProductModel Nimcha =>
        new("nimcha", "Nimcha vest", "Vest", "", "", "front", ["front"], [], null, "UZS", "review", "test", []);
}
