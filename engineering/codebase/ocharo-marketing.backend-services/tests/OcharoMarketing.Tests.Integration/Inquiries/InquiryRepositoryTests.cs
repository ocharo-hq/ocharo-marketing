using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Time.Testing;
using OcharoMarketing.Application.Inquiries.Enums;
using OcharoMarketing.Application.Inquiries.Models;
using OcharoMarketing.Application.Inquiries.Services;
using OcharoMarketing.Domain.Inquiries.Enums;
using OcharoMarketing.Infrastructure.Inquiries.Services;
using OcharoMarketing.Persistence.Inquiries.Repositories;
using OcharoMarketing.Tests.Support;
using WoD.Sdk.Beta.Be.Foundation.Errors;
using Xunit;

namespace OcharoMarketing.Tests.Integration.Inquiries;

/// <summary>The enquiry page's filters in SQL, and what a failed insert answers.</summary>
public sealed class InquiryRepositoryTests : IAsyncLifetime
{
    private static readonly DateTimeOffset Now = new(2026, 9, 29, 12, 0, 0, TimeSpan.Zero);

    private readonly MarketingDatabase _database = new();

    public Task InitializeAsync() => _database.InitializeAsync();
    public Task DisposeAsync() => _database.DisposeAsync();

    [Theory]
    [InlineData("name-ЖИЛЕТ")]
    [InlineData("CONTACT@example.test")]
    [InlineData("message-text")]
    [InlineData("PRODUCT-v01")]
    [InlineData("NOTE-text")]
    [InlineData("OWNER-text")]
    [InlineData("STEP-text")]
    [InlineData("the-WANTED")]
    public async Task List_ShouldFindAnEnquiry_ByEachTextItHolds(string searchText)
    {
        await using var db = _database.NewContext();
        var repository = new InquiryRepository(db);
        await repository.InsertAsync(Record("the-wanted-id") with
        {
            Name = "Name-Жилет",
            Contact = "contact@example.test",
            Message = "Message-Text",
            ProductId = "product-V01",
            Note = "note-text",
            AssignedTo = "owner-text",
            NextStep = "step-text",
        }, default);
        await repository.InsertAsync(Record("another"), default);

        var page = await repository.ListAsync(Criteria() with { SearchText = searchText }, default);

        page.Total.Should().Be(1);
        page.Items.Should().ContainSingle().Which.Id.Should().Be("the-wanted-id");
    }

    [Theory]
    [InlineData("100%")]
    [InlineData("a_b")]
    [InlineData(@"c\d")]
    public async Task List_ShouldReadWildcardsAsText(string searchText)
    {
        await using var db = _database.NewContext();
        var repository = new InquiryRepository(db);
        await repository.InsertAsync(Record("literal") with { Message = $"It says {searchText} here" }, default);
        await repository.InsertAsync(Record("wildcard") with { Message = "It says 1000 axb cd here" }, default);

        var page = await repository.ListAsync(Criteria() with { SearchText = searchText }, default);

        page.Items.Should().ContainSingle().Which.Id.Should().Be("literal");
    }

    [Fact]
    public async Task List_ShouldPageTheFollowUps_InTheOrderTheyAreDue()
    {
        await using var db = _database.NewContext();
        var repository = new InquiryRepository(db);
        await repository.InsertAsync(Record("later") with { FollowUpAt = Now.AddHours(2) }, default);
        await repository.InsertAsync(Record("overdue") with { FollowUpAt = Now.AddHours(-2) }, default);
        await repository.InsertAsync(Record("due") with { FollowUpAt = Now }, default);
        await repository.InsertAsync(
            Record("closed") with { FollowUpAt = Now, Status = InquiryStatus.Closed }, default);

        var due = await repository.ListAsync(
            Criteria() with { FollowUpStatus = InquiryFollowUpStatus.Due }, default);
        var second = await repository.ListAsync(
            Criteria() with { FollowUpStatus = InquiryFollowUpStatus.Scheduled, Offset = 1, Limit = 1 }, default);

        due.Items.Select(x => x.Id).Should().Equal("overdue", "due");
        (second.Total, second.Offset, second.Limit, second.ObservedAt).Should().Be((3, 1, 1, Now));
        second.Items.Should().ContainSingle().Which.Id.Should().Be("due");
    }

    [Theory]
    [InlineData(ProductPublicationStatus.Unknown, true)]
    [InlineData(ProductPublicationStatus.Published, false)]
    public async Task Submit_ShouldMarkThePieceUnverified_OnlyWhenTheCatalogueCouldNotAnswer(
        ProductPublicationStatus publication, bool isUnverified)
    {
        await using var db = _database.NewContext();
        var repository = new InquiryRepository(db);
        var service = new InquiryService(repository, new Verifier(publication), new FakeTimeProvider(Now));

        var (id, _) = await service.SubmitAsync(Input() with { ProductId = "nimcha-v01" }, default);
        await service.UpdateAsync(id, new InquiryUpdate(1, "contacted", "Checked"), default);

        (await repository.FindAsync(id, default))!.IsProductUnverified.Should().Be(isUnverified);
    }

    [Fact]
    public async Task Submit_ShouldAskNoCatalogue_WhenTheEnquiryNamesNoPiece()
    {
        await using var db = _database.NewContext();
        var service = new InquiryService(new InquiryRepository(db), new Verifier(null), new FakeTimeProvider(Now));

        var (id, _) = await service.SubmitAsync(Input(), default);

        (await new InquiryRepository(db).FindAsync(id, default))!.IsProductUnverified.Should().BeFalse();
    }

    [Theory]
    [InlineData("Email", "not an address")]
    [InlineData("TELEGRAM", "https://t.me/reader")]
    [InlineData("Phone", "call me")]
    public async Task Submit_ShouldCheckTheContact_WhateverTheMethodsCasing(string method, string contact)
    {
        await using var db = _database.NewContext();
        var service = new InquiryService(new InquiryRepository(db), new Verifier(null), new FakeTimeProvider(Now));

        var refused = await FluentActions
            .Awaiting(() => service.SubmitAsync(Input() with { ContactMethod = method, Contact = contact }, default))
            .Should().ThrowExactlyAsync<AppException>();

        ErrorStatus.Of(refused.Which).Should().Be(400);
    }

    [Fact]
    public async Task Insert_ShouldAnswerAConflict_OnlyWhenTheReferenceIsTaken()
    {
        await using var db = _database.NewContext();
        var repository = new InquiryRepository(db);
        await repository.InsertAsync(Record("taken"), default);

        var taken = await FluentActions.Awaiting(() => repository.InsertAsync(Record("taken"), default))
            .Should().ThrowExactlyAsync<AppException>();
        await FluentActions
            .Awaiting(() => repository.InsertAsync(Record("fresh") with { Name = new string('n', 201) }, default))
            .Should().ThrowExactlyAsync<DbUpdateException>();

        ErrorStatus.Of(taken.Which).Should().Be(409);
        await repository.InsertAsync(Record("fresh"), default);
    }

    private static InquiryCriteriaModel Criteria() => new() { ObservedAt = Now, Offset = 0, Limit = 20 };

    private static InquiryRecord Record(string id) => new(
        id, "hash", "Reader", InquiryContactMethod.Email, "reader@example.test", "Question", "/catalogue/", null, true,
        Now, InquiryStatus.New, 1);

    private static InquiryInput Input() => new(
        Guid.NewGuid().ToString(), "Reader", "email", "reader@example.test", "Question", "/catalogue/", null, true);

    private sealed class Verifier(ProductPublicationStatus? answer) : IPublishedProductVerifier
    {
        public Task<ProductPublicationStatus> VerifyAsync(string productId, CancellationToken ct) =>
            Task.FromResult(answer ?? throw new InvalidOperationException("No piece was named."));
    }
}
