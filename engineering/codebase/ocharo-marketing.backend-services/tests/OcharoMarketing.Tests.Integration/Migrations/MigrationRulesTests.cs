using System.Text.RegularExpressions;
using AwesomeAssertions;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Configuration;
using Npgsql;
using OcharoMarketing.Api.Configurations;
using OcharoMarketing.Domain.Core.Constants;
using OcharoMarketing.Domain.Core.Enums;
using OcharoMarketing.Domain.Core.Extensions;
using OcharoMarketing.Domain.Deliveries.Enums;
using OcharoMarketing.Domain.Generations.Enums;
using OcharoMarketing.Domain.Inquiries.Enums;
using OcharoMarketing.Domain.Posts.Enums;
using OcharoMarketing.Domain.Products.Enums;
using OcharoMarketing.Domain.Scanning.Enums;
using OcharoMarketing.Persistence;
using OcharoMarketing.Tests.Support;
using WoD.Sdk.Beta.Be.Data.Migrations.Bespoke;
using WoD.Sdk.Beta.Be.Testing.Data.Migrations.Lint;
using Xunit;

namespace OcharoMarketing.Tests.Integration.Migrations;

/// <summary>Covers the rules every migration file ships under and the vocabularies' checks.</summary>
public sealed class MigrationRulesTests : IAsyncLifetime
{
    /// <summary>The last file applied before the expand-only rule; a later one may carry <c>@contract</c>.</summary>
    private const int ExpandOnlyCutoff = 2;

    private readonly MarketingDatabase database = new();

    public Task InitializeAsync() => database.InitializeAsync();
    public Task DisposeAsync() => database.DisposeAsync();

    [Fact]
    public async Task Lint_ShouldFindNothing_InTheSetOrTheModel()
    {
        var settings = MarketingTestIdentity.Settings();
        settings["DatabaseSettings:ConnectionString"] = database.ConnectionString;
        var builder = WebApplication.CreateBuilder();
        builder.Configuration.AddInMemoryCollection(settings);
        builder.Configure();
        await using var app = builder.Build();
        await using var db = database.NewContext();

        await MigrationLint.AssertCleanAsync(app.Services, lint => lint
            .Publish(MarketingSchema.IdentitySet, "identity",
                new MigrationReferenceableTable("identity_users", ["id"], []),
                new MigrationReferenceableTable("identity_organizations", ["id"], []))
            .ExpandOnlyAfter(MarketingSchema.MigrationSet, ExpandOnlyCutoff)
            .CheckModel(MarketingSchema.MigrationSet, db.Model));
    }

    [Fact]
    public async Task Checks_ShouldAllowExactlyTheVocabulary()
    {
        var posting = ChannelConstants.Posting.Select(channel => channel.ToText()).ToArray();
        await AllowsAsync("ck_schedules_channel", posting);
        await AllowsAsync("ck_publication_operations_provider", posting);
        await AllowsAsync("ck_schedules_status", Texts<ScheduleStatus>());
        await AllowsAsync("ck_publication_operations_status", Texts<PublicationStatus>());
        await AllowsAsync("ck_metric_read_attempts_purpose", Texts<MetricReadType>());
        await AllowsAsync("ck_generation_jobs_kind", Texts<GenerationJobType>());
        await AllowsAsync("ck_generation_jobs_status", Texts<GenerationJobStatus>());
        await AllowsAsync("ck_source_analyses_status", Texts<SourceAnalysisStatus>());
        await AllowsAsync("ck_source_analyses_locale", Texts<LocaleType>());
        await AllowsAsync("ck_products_source", Texts<ProductSourceType>());
        await AllowsAsync("ck_inquiries_contact_method", Texts<InquiryContactMethod>());
        await AllowsAsync("ck_inquiries_status", Texts<InquiryStatus>());
        await AllowsAsync("ck_inquiry_activities_status", Texts<InquiryStatus>());
        await AllowsAsync("ck_write_operations_type", Texts<WriteOperationType>());
        // Stale is read from the settings, so no row may hold it.
        await AllowsAsync("ck_delivery_connections_verification_status",
            Texts<ConnectionVerificationStatus>().Except([ConnectionVerificationStatus.Stale.ToText()]));
    }

    private async Task AllowsAsync(string constraint, IEnumerable<string> texts)
    {
        await using var connection = new NpgsqlConnection(database.ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand("SELECT pg_get_constraintdef(oid) FROM pg_constraint "
            + "WHERE conname = $1 AND connamespace = 'marketing'::regnamespace AND convalidated", connection);
        command.Parameters.Add(new NpgsqlParameter { Value = constraint });
        var definition = await command.ExecuteScalarAsync() as string;

        definition.Should().NotBeNull($"{constraint} holds the column");
        Regex.Matches(definition!, "'([^']*)'").Select(match => match.Groups[1].Value)
            .Should().BeEquivalentTo(texts, constraint);
    }

    private static string[] Texts<TEnum>() where TEnum : struct, Enum =>
        Enum.GetValues<TEnum>().Select(value => value.ToText()).ToArray();
}
