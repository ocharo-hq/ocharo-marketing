using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using OcharoMarketing.Application.Posts.Commands;
using OcharoMarketing.Application.Posts.Models;
using OcharoMarketing.Domain.Posts.Enums;
using OcharoMarketing.Infrastructure.Posts.CommandHandlers;
using OcharoMarketing.Persistence;
using OcharoMarketing.Persistence.Posts.Repositories;
using OcharoMarketing.Persistence.Products.Repositories;
using OcharoMarketing.Tests.Support;
using WoD.Sdk.Beta.Be.Foundation.Errors;
using WoD.Sdk.Beta.Be.Mediator.Result;
using Xunit;

namespace OcharoMarketing.Tests.Integration.Posts;

/// <summary>A Studio review export becomes one draft, however often and from wherever it is sent.</summary>
public sealed class CreativeImportTests : IAsyncLifetime
{
    /// <summary>The design each manifest carries, its name left out.</summary>
    private const string Design = """
        {"schemaVersion":2,"name":NAME,"parts":{"10":{"scale":1.5,"materialId":"atlas-blue"},
        "9":[1,0.1,1e+21,0,null,true],"é🌷":{}}}
        """;

    private readonly PostRig rig = new();

    public Task InitializeAsync() => rig.InitializeAsync();
    public Task DisposeAsync() => rig.DisposeAsync();

    // Studio's own hash of each design, from the canonicalJson of its CreativeHandoff.ts.
    [Theory]
    [InlineData("Lola \U0001F337 look", "6f8c3d7109e55d3f860c3a1e7a53339f431ec196a8ed68740e25dd66bf4e85fc")]
    [InlineData("Oq\u00a0libos", "f98398fdab554a4d2fc50f2f477ae65cc35be17100d8b13841a88d09986a4691")]
    public async Task Import_ShouldAcceptStudiosHashAndAnEmptyNote_WhateverTheLookIsCalled(string name, string hash)
    {
        var manifest = Manifest(name, hash);

        var imported = Value(await ImportAsync(manifest));

        imported.Reused.Should().BeFalse();
        imported.Draft!.Title.Should().Be("Studio review · " + name);
        imported.Draft.Status.Should().Be(DraftStatus.Draft);
    }

    [Fact]
    public async Task Import_ShouldAnswerTheFirstDraft_WhenRepeatedOrSentTwiceAtOnce()
    {
        var manifest = Manifest();

        var both = await Task.WhenAll(ImportAsync(manifest), ImportAsync(manifest));
        var again = Value(await ImportAsync(manifest));

        both.Select(x => Value(x).Reused).Should().BeEquivalentTo([true, false]);
        both.Select(x => Value(x).Draft!.Id).Distinct().Should().ContainSingle().Which.Should().Be(again.Draft!.Id);
        again.Reused.Should().BeTrue();
        await using var db = rig.NewContext();
        (await db.DraftRevisions.CountAsync()).Should().Be(1);
    }

    [Fact]
    public async Task Import_ShouldAnswerTheDraft_WhenAnEarlierImportWasCutOffBeforeItsReceipt()
    {
        var manifest = Manifest();
        var first = Value(await ImportAsync(manifest)).Draft!;
        await using (var db = rig.NewContext())
            await db.Metadata.Where(x => x.Id.StartsWith("setting:creative-export:")).ExecuteDeleteAsync();

        var retried = Value(await ImportAsync(manifest));

        retried.Reused.Should().BeTrue();
        retried.Draft!.Id.Should().Be(first.Id);
        // The retry wrote the receipt the first import never did.
        await using var check = rig.NewContext();
        (await new PostRepository(check).FindImportReceiptAsync(first.Id, default)).Should().NotBeNull();
    }

    [Fact]
    public async Task Import_ShouldConflict_WhenTheSameExportBringsAnotherManifestOrProduct()
    {
        var export = Guid.NewGuid();
        await ImportAsync(Manifest(export: export));

        ErrorOf(await ImportAsync(Manifest(export: export, note: "Changed"))).Type.Should().Be(AppErrorType.Conflict);
        ErrorOf(await ImportAsync(Manifest(export: export), "another")).Type.Should().Be(AppErrorType.Conflict);
    }

    [Fact]
    public async Task Import_ShouldMakeANewDraft_WhenTheFirstOneWasDeleted()
    {
        var manifest = Manifest();
        var first = Value(await ImportAsync(manifest)).Draft!;
        await using (var db = rig.NewContext())
            await new PostRepository(db).DeleteDraftAsync(first.Id, default);

        var second = Value(await ImportAsync(manifest));

        second.Reused.Should().BeFalse();
        second.Draft!.Id.Should().Be(first.Id);
    }

    [Theory]
    [InlineData(@"""half \ud83c pair""")]
    [InlineData(@"""nul \u0000""")]
    [InlineData("5")]
    public async Task Import_ShouldAnswerInvalid_WhenTheNameIsNoStorableText(string nameJson)
    {
        var refused = ErrorOf(await ImportAsync(Manifest(nameJson: nameJson)));

        refused.Type.Should().Be(AppErrorType.Validation);
        refused.Message.Should().Be("The Studio review manifest is invalid or does not match its image.");
    }

    [Fact]
    public async Task Import_ShouldRefuse_WhenTheProductIsWithdrawn()
    {
        await rig.WithdrawAsync("lola", "Lola coat");

        var refused = (await FluentActions.Awaiting(() => ImportAsync(Manifest(), "lola"))
            .Should().ThrowExactlyAsync<AppException>()).Which;

        ErrorStatus.Of(refused).Should().Be(409);
        await using var db = rig.NewContext();
        (await db.Drafts.CountAsync()).Should().Be(0);
    }

    private async Task<AppResult<CreativeImportModel>> ImportAsync(byte[] manifest, string productId = "nimcha")
    {
        await using var db = rig.NewContext();
        return await Handler(db).HandleAsync(
            new CreativeImportCommand { Manifest = manifest, Image = PostRig.Png, ProductId = productId }, default);
    }

    private CreativeImportCommandHandler Handler(OcharoMarketingDbContext db) =>
        new(new PostRepository(db), new ProductRepository(db), rig.Assets(db), PostRig.Cards, rig.Clock);

    private static CreativeImportModel Value(AppResult<CreativeImportModel> result) =>
        result.Match(ok => ok.Data, fail => throw new InvalidOperationException(fail.Error.Message));

    private static AppError ErrorOf(AppResult<CreativeImportModel> result) =>
        result.Match(_ => throw new InvalidOperationException("The import passed."), fail => fail.Error);

    /// <summary>A manifest as Studio writes it: two releases, for the garment and its model holder.</summary>
    private static byte[] Manifest(
        string name = "Oq\u00a0libos",
        string hash = "f98398fdab554a4d2fc50f2f477ae65cc35be17100d8b13841a88d09986a4691",
        Guid? export = null,
        string note = "",
        string? nameJson = null)
    {
        var image = Convert.ToHexStringLower(SHA256.HashData(PostRig.Png));
        var release = new string('a', 64);
        var json = $$"""
            {
              "schemaVersion": 1, "exportId": "{{export ?? Guid.NewGuid()}}", "createdAt": "2026-12-23T09:00:00.000Z",
              "source": {
                "application": "ocharo-studio", "workspaceId": "w", "lookId": "look-1", "revision": 3 },
              "design": {
                "document": {{Design.Replace("NAME", nameJson ?? JsonSerializer.Serialize(name))}},
                "sha256": "{{hash}}" },
              "assetReleases": [
                { "id": "garment", "sha256": "{{release}}" }, { "id": "model-holder", "sha256": "{{release}}" }],
              "materials": [],
              "derivative": {
                "fileName": "look.png", "sha256": "{{image}}", "mediaType": "image/png",
                "bytes": {{PostRig.Png.Length}}, "classification": "creative-visualization" },
              "sourceApproval": { "status": "approved-for-review", "note": "{{note}}" }
            }
            """;
        return Encoding.UTF8.GetBytes(json);
    }
}
