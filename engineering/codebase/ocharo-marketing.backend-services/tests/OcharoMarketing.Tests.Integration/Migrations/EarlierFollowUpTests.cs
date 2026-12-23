using AwesomeAssertions;
using Npgsql;
using OcharoMarketing.Application.Inquiries.Models;
using OcharoMarketing.Domain.Inquiries.Enums;
using OcharoMarketing.Persistence.Core.Repositories;
using OcharoMarketing.Persistence.Inquiries.Repositories;
using OcharoMarketing.Tests.Support;
using Xunit;

namespace OcharoMarketing.Tests.Integration.Migrations;

/// <summary>Covers a follow-up recorded under a taken reference: it goes with its own enquiry.</summary>
public sealed class EarlierFollowUpTests : IAsyncLifetime
{
    private const string Enquiries = "SELECT string_agg(i.id || ' ' || i.fingerprint || ' ' || i.revision || ' ' "
        + "|| COALESCE(a.revision || ':' || a.note, '-'), ', ' ORDER BY i.id) FROM marketing.inquiries AS i "
        + "LEFT JOIN marketing.inquiry_activities AS a ON a.inquiry_id = i.id";

    private readonly MarketingDatabase database = new();

    public Task InitializeAsync() => database.InitializeAsync();
    public Task DisposeAsync() => database.DisposeAsync();

    [Fact]
    public async Task Adopt_ShouldGiveTheFollowUpToItsOwnEnquiry_WhenOneReferenceCarriesOtherWords()
    {
        await SubmitAsync("first-words");
        await AdoptAsync();
        await SubmitAsync("other-words", note: "Called the second one");

        (await AdoptAsync()).Should().Be(1);

        (await TextAsync(Enquiries)).Should()
            .Be("same first-words 1 -, same-other-wo other-words 2 2:Called the second one");
        await FollowUpAsync("same", 1);
        await FollowUpAsync("same-other-wo", 2);
    }

    [Fact]
    public async Task Adopt_ShouldKeepAFollowedUpRepeatApart_SoNoFollowUpIsLost()
    {
        await SubmitAsync("words");
        await AdoptAsync();
        await SubmitAsync("words", note: "Called again");

        (await AdoptAsync()).Should().Be(1);
        (await AdoptAsync()).Should().Be(0);

        (await TextAsync(Enquiries)).Should().Be("same words 1 -, same-words words 2 2:Called again");
        (await TextAsync("SELECT count(*)::text FROM marketing.metadata")).Should().Be("0");
        await FollowUpAsync("same", 1);
        await FollowUpAsync("same-words", 2);
    }

    /// <summary>Follows an enquiry up as an operator does on the new image.</summary>
    private async Task FollowUpAsync(string id, int revision)
    {
        await using var db = database.NewContext();
        var inquiries = new InquiryRepository(db);
        var inquiry = (await inquiries.FindAsync(id, default))!;
        var now = DateTimeOffset.UtcNow;
        var closed = inquiry with { Status = InquiryStatus.Closed, Revision = revision + 1, UpdatedAt = now };

        await inquiries.UpdateAsync(
            closed,
            revision,
            new InquiryActivity(revision + 1, now, "member", InquiryStatus.Closed, null, null, null, null),
            default);
    }

    /// <summary>Saves an enquiry as the earlier image does, followed up once when it has a note.</summary>
    private async Task SubmitAsync(string fingerprint, string? note = null)
    {
        var state = note is null ? "\"status\":\"new\",\"revision\":1" : "\"status\":\"contacted\",\"revision\":2";
        await TextAsync($$"""
            INSERT INTO marketing.metadata VALUES ('inquiry:same', '{"id":"same","fingerprint":"{{fingerprint}}",
                "name":"Reader","contactMethod":"email","contact":"reader@example.test","message":"Hello",
                "sourcePath":"/journal/","consent":true,"createdAt":"2026-12-01T08:00:00Z",{{state}}}')
            """);
        if (note is not null)
            await TextAsync($$"""
                INSERT INTO marketing.metadata VALUES ('inquiry-activity:same:0000000002', '{"revision":2,
                    "recordedAt":"2026-12-02T08:00:00Z","actor":"member","status":"contacted","note":"{{note}}"}')
                """);
    }

    private async Task<int> AdoptAsync()
    {
        await using var db = database.NewContext();
        return await new MarketingRepository(db).AdoptEarlierRowsAsync(default);
    }

    private async Task<string?> TextAsync(string sql)
    {
        await using var connection = new NpgsqlConnection(database.ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        return (await command.ExecuteScalarAsync())?.ToString() is { Length: > 0 } text ? text : null;
    }
}
