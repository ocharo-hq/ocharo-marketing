using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using OcharoMarketing.Application.Providers;
using OcharoMarketing.Application.Scanning.Repositories;
using OcharoMarketing.Application.Scanning.Services;
using OcharoMarketing.Domain.Core.Enums;
using OcharoMarketing.Domain.Scanning;
using OcharoMarketing.Domain.Scanning.Enums;
using OcharoMarketing.Infrastructure.Scanning.BackgroundServices;
using OcharoMarketing.Infrastructure.Scanning.Constants;
using OcharoMarketing.Infrastructure.Scanning.Services;
using OcharoMarketing.Persistence.Scanning.Repositories;
using OcharoMarketing.Tests.Support;
using WoD.Sdk.Beta.Be.Testing;
using Xunit;

namespace OcharoMarketing.Tests.Integration.Scanning;

/// <summary>A start settles the analyses an earlier process left pending.</summary>
public sealed class SourceAnalysisRecoveryTests : IAsyncLifetime
{
    private readonly MarketingDatabase database = new();
    private readonly FakeTimeProvider clock = new(new DateTimeOffset(2026, 12, 23, 9, 0, 0, TimeSpan.Zero));

    public Task InitializeAsync() => database.InitializeAsync();

    public Task DisposeAsync() => database.DisposeAsync();

    [Fact]
    public async Task Start_ShouldMarkOldPendingAnalysesUnknown_AndTheYoungOnesOnceTheirLeaseEnds()
    {
        await SaveAsync("old", SourceAnalysisStatus.Pending, SourceAnalysisConstants.Lease);
        await SaveAsync("young", SourceAnalysisStatus.Pending, TimeSpan.FromMinutes(1));
        await SaveAsync("ready", SourceAnalysisStatus.Ready, SourceAnalysisConstants.Lease * 2);
        await using var services = new ServiceCollection()
            .AddScoped(_ => database.NewContext())
            .AddScoped<ISourceAnalysisRepository, SourceAnalysisRepository>()
            .AddScoped<ISourceAnalysisService>(provider => new SourceAnalysisService(
                provider.GetRequiredService<ISourceAnalysisRepository>(),
                null!,
                Array.Empty<IContentAssistanceBroker>(),
                clock))
            .BuildServiceProvider();
        using var recovery = new SourceAnalysisRecoveryBackgroundService(
            services.GetRequiredService<IServiceScopeFactory>(),
            NullLogger<SourceAnalysisRecoveryBackgroundService>.Instance,
            clock,
            MarketingPostgres.NoStore());

        await recovery.StartAsync(default);

        var old = await UntilUnknownAsync("old");
        old.Message.Should().Contain("The server stopped before the answer was saved");
        old.Revision.Should().Be(2);
        old.UpdatedAt.Should().Be(clock.GetUtcNow());
        (await FindAsync("young")).Status.Should().Be(SourceAnalysisStatus.Pending);
        (await FindAsync("ready")).Status.Should().Be(SourceAnalysisStatus.Ready);

        await UntilUnknownAsync("young", advance: true);
        (await FindAsync("ready")).Status.Should().Be(SourceAnalysisStatus.Ready);
        await recovery.StopAsync(default);
    }

    private Task<SourceAnalysisRecord> UntilUnknownAsync(string id, bool advance = false) =>
        PollingExtensions.UntilAsync(
            () =>
            {
                if (advance) clock.Advance(TimeSpan.FromMinutes(1));
                return FindAsync(id);
            },
            record => record.Status == SourceAnalysisStatus.Unknown,
            TimeSpan.FromSeconds(10),
            TimeSpan.FromMilliseconds(25));

    private async Task<SourceAnalysisRecord> FindAsync(string id)
    {
        await using var db = database.NewContext();
        return (await new SourceAnalysisRepository(db).FindAsync(id, default))!;
    }

    private async Task SaveAsync(string id, SourceAnalysisStatus status, TimeSpan age)
    {
        await using var db = database.NewContext();
        var startedAt = clock.GetUtcNow() - age;
        (await new SourceAnalysisRepository(db).TryCreateAsync(
            new SourceAnalysisRecord
            {
                Id = id,
                Status = status,
                Provider = "openai",
                Locale = LocaleType.Uz,
                RequestFingerprint = id,
                Message = "Analysis started.",
                CreatedAt = startedAt,
                UpdatedAt = startedAt,
            },
            default)).Should().BeTrue();
    }
}
