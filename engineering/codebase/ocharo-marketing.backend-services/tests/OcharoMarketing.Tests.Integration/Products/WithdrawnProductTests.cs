using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using OcharoMarketing.Application.Posts.Models;
using OcharoMarketing.Application.Products.Models;
using OcharoMarketing.Domain.Core.Enums;
using OcharoMarketing.Domain.Products.Enums;
using OcharoMarketing.Persistence.Products.Repositories;
using OcharoMarketing.Tests.Integration.Posts;
using OcharoMarketing.Tests.Support;
using WoD.Sdk.Beta.Be.Foundation.Errors;
using Xunit;

namespace OcharoMarketing.Tests.Integration.Products;

/// <summary>Nothing new is made from a product the catalogue withdrew.</summary>
public sealed class WithdrawnProductTests : IAsyncLifetime
{
    private readonly PostRig rig = new();

    public Task InitializeAsync() => rig.InitializeAsync();
    public Task DisposeAsync() => rig.DisposeAsync();

    [Fact]
    public async Task Draft_ShouldBeRefusedWithTheDay_WhenItsProductIsWithdrawn()
    {
        await rig.WithdrawAsync("lola", "Lola coat");

        await RefusedAsync(service => service.SaveDraftAsync(
            null, PostRig.Input() with { ProductId = "lola" }, default));
    }

    [Fact]
    public async Task ApproveScheduleAndDuplicate_ShouldBeRefused_WhenTheProductIsWithdrawnMeanwhile()
    {
        await using (var db = rig.NewContext())
            await new ProductRepository(db).UpsertProductAsync(
                PostRig.Product("lola", "Lola coat"), ProductSourceType.Catalogue, default);
        var approved = await rig.ApprovedAsync(PostRig.Input() with { ProductId = "lola" });
        await rig.WithdrawAsync("lola", "Lola coat");

        await RefusedAsync(service => service.ApproveAsync(approved.Id, 1, default));
        await RefusedAsync(service => service.ScheduleAsync(
            approved.Id, new ScheduleInput(1, ChannelType.Telegram, PostRig.Now.AddDays(1)), default));
        await RefusedAsync(service => service.DuplicateAsync(approved.Id, default));
    }

    [Fact]
    public async Task Page_ShouldSplitListedFromWithdrawnAndSearchNames()
    {
        await rig.WithdrawAsync("lola", "Lola coat");
        await using var db = rig.NewContext();
        var products = new ProductRepository(db);

        (await IdsAsync(products, new ProductFilterModel())).Should().Equal("lola", "nimcha");
        (await IdsAsync(products, new ProductFilterModel { IsWithdrawn = true })).Should().Equal("lola");
        (await IdsAsync(products, new ProductFilterModel { IsWithdrawn = false })).Should().Equal("nimcha");
        (await IdsAsync(products, new ProductFilterModel { SearchText = "COAT" })).Should().Equal("lola");
    }

    [Fact]
    public async Task Upsert_ShouldKeepOneRow_WhenTwoFeedsWriteTheSameProductAtOnce()
    {
        await using var first = rig.NewContext();
        await using var second = rig.NewContext();

        var isNew = await Task.WhenAll(
            new ProductRepository(first).UpsertProductAsync(
                PostRig.Product("lola", "Lola coat"), ProductSourceType.Catalogue, default),
            new ProductRepository(second).UpsertProductAsync(
                PostRig.Product("lola", "Lola coat"), ProductSourceType.Catalogue, default));

        isNew.Should().BeEquivalentTo([true, false]);
    }

    [Fact]
    public async Task Upsert_ShouldSaveTheNextProduct_WhenTheDatabaseRefusedOne()
    {
        await using var db = rig.NewContext();
        var products = new ProductRepository(db);
        await FluentActions
            .Awaiting(() => products.UpsertProductAsync(
                PostRig.Product("bad", "Nim\0cha"), ProductSourceType.Catalogue, default))
            .Should().ThrowAsync<DbUpdateException>();

        var isNew = await products.UpsertProductAsync(
            PostRig.Product("lola", "Lola coat"), ProductSourceType.Catalogue, default);

        isNew.Should().BeTrue();
        (await products.FindProductAsync("bad", default)).Should().BeNull();
    }

    private static async Task<IEnumerable<string>> IdsAsync(ProductRepository products, ProductFilterModel filter) =>
        (await products.GetProductPageAsync(filter, PostRig.Page(1, 10), default)).Items
            .Select(x => x.Id);

    private async Task RefusedAsync(Func<Infrastructure.Posts.Services.MarketingService, Task> action)
    {
        await using var db = rig.NewContext();
        var refused = (await FluentActions.Awaiting(() => action(rig.Service(db)))
            .Should().ThrowExactlyAsync<AppException>()).Which;
        ErrorStatus.Of(refused).Should().Be(409);
        refused.Error.Message.Should().Be(
            "Lola coat was withdrawn from the catalogue on 22 December 2026. Choose a product that is still listed.");
    }
}
