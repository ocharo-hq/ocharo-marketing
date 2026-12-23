using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;
using OcharoMarketing.Application.Core;
using OcharoMarketing.Application.Core.Constants;
using OcharoMarketing.Application.Core.Errors;
using OcharoMarketing.Application.Core.Models;
using OcharoMarketing.Application.Core.Repositories;
using OcharoMarketing.Domain.Core.Entities;
using OcharoMarketing.Domain.Core.Enums;
using OcharoMarketing.Domain.Core.Extensions;
using WoD.Sdk.Beta.Be.Foundation.Errors;

namespace OcharoMarketing.Persistence.Core.Repositories;

/// <summary>Keeps one row per write a client named, across hosts and restarts.</summary>
public sealed partial class WriteOperationRepository(
    OcharoMarketingDbContext db,
    TimeProvider time,
    ILogger<WriteOperationRepository>? logger = null) : IWriteOperationRepository
{
    private readonly ILogger _logger = logger ?? NullLogger<WriteOperationRepository>.Instance;

    /// <summary>How long a paid call may take; one that runs longer stopped with its host.</summary>
    internal static readonly TimeSpan Lease = TimeSpan.FromMinutes(10);

    /// <summary>How long a completed write answers its repeats.</summary>
    internal static readonly TimeSpan Retention = TimeSpan.FromDays(30);

    public async Task<T> RunAsync<T>(
        WriteOperationModel operation,
        WriteOperationType type,
        object input,
        Func<CancellationToken, Task<T>> work,
        CancellationToken ct)
    {
        var fingerprint = Fingerprint(type, input);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        if (!await TryAddWithinPatienceAsync(operation, type, fingerprint, ct))
            return Answer<T>(await FindAsync(operation, ct), fingerprint);

        var result = await work(ct);
        await CompleteAsync(operation, result, ct);
        await transaction.CommitAsync(ct);
        return result;
    }

    public async Task<T> RunPaidAsync<T>(
        WriteOperationModel operation,
        WriteOperationType type,
        object input,
        Func<CancellationToken, Task<T>> work,
        CancellationToken ct)
    {
        var fingerprint = Fingerprint(type, input);
        if (!await TryAddAsync(operation, type, fingerprint, ct))
            return Answer<T>(await FindAsync(operation, ct), fingerprint);

        T result;
        try
        {
            result = await work(CancellationToken.None);
        }
        catch (AppException exception) when (!MarketingErrors.IsMarked(exception.Error, MarketingErrors.UnknownKey))
        {
            // The provider took nothing, so the same write may be asked again.
            await Row(operation).ExecuteDeleteAsync(CancellationToken.None);
            throw;
        }
        catch (Exception)
        {
            await MarkUnknownAsync(operation);
            throw;
        }

        try
        {
            await CompleteAsync(operation, result, CancellationToken.None);
        }
        catch (Exception exception)
        {
            // The person gets what was paid for all the same; only a repeat has nothing to answer.
            LogAnswerNotStored(operation.Id, exception.GetType().Name);
            await TryMarkUnknownAsync(operation);
        }

        return result;
    }

    public Task<int> DeleteExpiredAsync(CancellationToken ct)
    {
        var oldest = time.GetUtcNow().ToUniversalTime() - Retention;
        return db.WriteOperations
            .Where(x => x.Status == WriteOperationStatus.Completed && x.StartedAt < oldest)
            .ExecuteDeleteAsync(ct);
    }

    /// <summary>Adds the write's row, waiting a little while its first request holds the same id.</summary>
    private async Task<bool> TryAddWithinPatienceAsync(
        WriteOperationModel operation,
        WriteOperationType type,
        string fingerprint,
        CancellationToken ct)
    {
        try
        {
            await db.Database.ExecuteSqlAsync($"SET LOCAL lock_timeout = '5s'", ct);
            var isFirst = await TryAddAsync(operation, type, fingerprint, ct);
            await db.Database.ExecuteSqlAsync($"SET LOCAL lock_timeout TO DEFAULT", ct);
            return isFirst;
        }
        catch (PostgresException exception) when (exception.SqlState == PostgresErrorCodes.LockNotAvailable)
        {
            throw Running();
        }
    }

    /// <summary>Adds the write's row; false when the organization used the id before.</summary>
    private async Task<bool> TryAddAsync(
        WriteOperationModel operation,
        WriteOperationType type,
        string fingerprint,
        CancellationToken ct)
    {
        var added = await db.Database.ExecuteSqlAsync(
            $"""
             INSERT INTO marketing.write_operations (organization_id, id, type, fingerprint, status, started_at)
             VALUES ({operation.OrganizationId}, {operation.Id}, {type.ToText()}, {fingerprint},
                 {WriteOperationStatus.Running.ToText()}, {time.GetUtcNow().ToUniversalTime()})
             ON CONFLICT (organization_id, id) DO NOTHING
             """,
            ct);
        return added == 1;
    }

    private Task CompleteAsync<T>(WriteOperationModel operation, T result, CancellationToken ct)
    {
        var json = MarketingJson.Write(result);
        return Row(operation).ExecuteUpdateAsync(
            update => update
                .SetProperty(x => x.Status, WriteOperationStatus.Completed)
                .SetProperty(x => x.ResultJson, json),
            ct);
    }

    private Task MarkUnknownAsync(WriteOperationModel operation) =>
        Row(operation).ExecuteUpdateAsync(
            update => update.SetProperty(x => x.Status, WriteOperationStatus.Unknown),
            CancellationToken.None);

    /// <summary>Marks a paid call whose answer was not stored; a row left running reads as unknown in time.</summary>
    private async Task TryMarkUnknownAsync(WriteOperationModel operation)
    {
        try
        {
            await MarkUnknownAsync(operation);
        }
        catch (Exception exception)
        {
            LogAnswerNotStored(operation.Id, exception.GetType().Name);
        }
    }

    private Task<WriteOperationEntity?> FindAsync(WriteOperationModel operation, CancellationToken ct) =>
        Row(operation).AsNoTracking().SingleOrDefaultAsync(ct);

    private IQueryable<WriteOperationEntity> Row(WriteOperationModel operation) =>
        db.WriteOperations.Where(x => x.OrganizationId == operation.OrganizationId && x.Id == operation.Id);

    /// <summary>Answers a repeat with the first result, or refuses it with the reason there is none.</summary>
    private T Answer<T>(WriteOperationEntity? first, string fingerprint)
    {
        // The first request failed between the two reads and left nothing.
        if (first is null) throw Running();
        if (first.Fingerprint != fingerprint)
            throw new AppException(MarketingErrors.Conflict(
                ConflictReasonConstants.OperationReused,
                "This operation id already names another request. Send the new one under its own id."));
        return first.Status switch
        {
            WriteOperationStatus.Completed => MarketingJson.Read<T>(first.ResultJson!),
            WriteOperationStatus.Running when first.StartedAt > time.GetUtcNow() - Lease => throw Running(),
            _ => throw new AppException(MarketingErrors.Conflict(
                ConflictReasonConstants.OperationUnknown,
                "The provider may have been paid for this request, and its answer is lost. Check the provider "
                    + "before asking anew.")),
        };
    }

    private static AppException Running() => new(MarketingErrors.Conflict(
        ConflictReasonConstants.OperationRunning,
        "The first request with this operation id still runs. Ask again shortly."));

    private static string Fingerprint(WriteOperationType type, object input) => Convert.ToHexStringLower(
        SHA256.HashData(Encoding.UTF8.GetBytes($"{type.ToText()}\n{MarketingJson.Write(input)}")));

    [LoggerMessage(EventId = 2701, Level = LogLevel.Warning,
        Message = "Paid answer of operation {OperationId} not stored ({ExceptionType}); its repeats are refused")]
    private partial void LogAnswerNotStored(Guid operationId, string exceptionType);
}
