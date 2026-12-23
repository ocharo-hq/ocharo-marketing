using OcharoMarketing.Application.Core.Models;
using OcharoMarketing.Domain.Core.Enums;

namespace OcharoMarketing.Application.Core.Repositories;

/// <summary>Runs a write a client named once, and answers its repeats with what the first request made.</summary>
/// <remarks>An id with other input, one that still runs and one whose outcome is lost are refused by name.</remarks>
public interface IWriteOperationRepository
{
    /// <summary>Runs a write whose rows commit together with its result, so a stopped one left nothing.</summary>
    /// <param name="operation">The write's name.</param>
    /// <param name="type">What the write does.</param>
    /// <param name="input">What was asked; a repeat must ask the same.</param>
    /// <param name="work">The write, returning the ids of what it made; a failure undoes all of it.</param>
    /// <param name="ct">Cancels the write.</param>
    Task<T> RunAsync<T>(
        WriteOperationModel operation,
        WriteOperationType type,
        object input,
        Func<CancellationToken, Task<T>> work,
        CancellationToken ct);

    /// <summary>Runs a paid call while the client waits; one whose outcome is lost is never made again.</summary>
    /// <param name="operation">The call's name.</param>
    /// <param name="type">What the call does.</param>
    /// <param name="input">What was asked; a repeat must ask the same.</param>
    /// <param name="work">The call; it goes on when the client leaves, so a repeat gets what was paid for.</param>
    /// <param name="ct">Cancels the wait before the call.</param>
    Task<T> RunPaidAsync<T>(
        WriteOperationModel operation,
        WriteOperationType type,
        object input,
        Func<CancellationToken, Task<T>> work,
        CancellationToken ct);

    /// <summary>Forgets the completed writes no client sends again; one that runs or got lost stays.</summary>
    /// <param name="ct">Cancels the write.</param>
    /// <returns>How many were forgotten.</returns>
    Task<int> DeleteExpiredAsync(CancellationToken ct);
}
