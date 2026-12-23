using AwesomeAssertions;
using OcharoMarketing.Application.Core.Models;
using OcharoMarketing.Application.Products.Models;
using OcharoMarketing.Domain.Products.Enums;
using OcharoMarketing.Persistence.Core.Repositories;
using OcharoMarketing.Persistence.Products.Repositories;
using OcharoMarketing.Tests.Support;
using Xunit;

namespace OcharoMarketing.Tests.Integration.Products;

/// <summary>The withdrawn mark: a feed's product keeps its row when the feed stops listing it.</summary>
public sealed class ProductRepositoryTests : IAsyncLifetime
{
    private static readonly DateTimeOffset Now = new(2026, 12, 23, 9, 0, 0, TimeSpan.Zero);
    private readonly MarketingDatabase database = new();

    public Task InitializeAsync() => database.InitializeAsync();
    public Task DisposeAsync() => database.DisposeAsync();

    [Fact]
    public async Task WithdrawAbsent_ShouldMarkOnlyThatFeedsUnlistedProducts_ThenClearWhenListedAgain()
    {
        await using var db = database.NewContext();
        await new MarketingRepository(db).SeedAsync(
            new BrandModel("OCHARO", "Asia/Tashkent", null), [Product("seeded")], default);
        var products = new ProductRepository(db);
        await products.UpsertProductAsync(Product("listed"), ProductSourceType.Catalogue, default);
        await products.UpsertProductAsync(Product("gone"), ProductSourceType.Catalogue, default);
        await products.UpsertProductAsync(Product("released"), ProductSourceType.Platform, default);

        var withdrawn = await products.WithdrawAbsentAsync(ProductSourceType.Catalogue, ["listed"], Now, default);
        var again = await products.WithdrawAbsentAsync(
            ProductSourceType.Catalogue, ["listed"], Now.AddDays(1), default);

        withdrawn.Should().Equal("gone");
        again.Should().BeEmpty();
        (await products.GetProductsAsync(default)).Where(product => product.WithdrawnAt is not null)
            .Should().ContainSingle().Which.Id.Should().Be("gone");
        (await products.FindProductAsync("gone", default))!.WithdrawnAt.Should().Be(Now);

        (await products.UpsertProductAsync(Product("gone"), ProductSourceType.Catalogue, default)).Should().BeFalse();
        (await products.FindProductAsync("gone", default))!.WithdrawnAt.Should().BeNull();
    }

    [Fact]
    public async Task WithdrawAbsent_ShouldRefuse_WhenTheSourceIsTheSeed()
    {
        await using var db = database.NewContext();
        await FluentActions
            .Awaiting(() => new ProductRepository(db).WithdrawAbsentAsync(ProductSourceType.Seed, [], Now, default))
            .Should().ThrowExactlyAsync<ArgumentException>();
    }

    private static ProductModel Product(string id) =>
        new(id, id, "nimcha", "", "", "front", ["front"], [], null, "UZS", "review", "test", []);
}
