using OcharoMarketing.Application.Automation.Enums;
using OcharoMarketing.Application.Automation.Models;

namespace OcharoMarketing.Application.Automation.Repositories;

/// <summary>Accesses the automation settings, the last unattended passes and the announced Blog stories.</summary>
public interface IAutomationRepository
{
    /// <summary>Finds the saved settings with the revision their row holds; null while nothing was saved.</summary>
    Task<AutomationSettingsModel?> FindSettingsAsync(CancellationToken cancellationToken);

    /// <summary>Saves the settings and returns them with their new revision.</summary>
    /// <param name="settings">The settings; their own revision is ignored.</param>
    /// <param name="expectedRevision">The revision they were read at, 0 for none saved; null replaces any.</param>
    /// <param name="cancellationToken">Token to cancel the write.</param>
    Task<AutomationSettingsModel> SaveSettingsAsync(
        AutomationSettingsModel settings,
        int? expectedRevision,
        CancellationToken cancellationToken);

    /// <summary>Finds what the last unattended passes did; null before the first.</summary>
    Task<AutomationRunModel?> FindRunAsync(CancellationToken cancellationToken);

    /// <summary>Updates what the last unattended passes did, one writer at a time, and returns the result.</summary>
    /// <param name="update">Makes the new record from the stored one.</param>
    /// <param name="cancellationToken">Token to cancel the write.</param>
    Task<AutomationRunModel> UpdateRunAsync(
        Func<AutomationRunModel, AutomationRunModel> update,
        CancellationToken cancellationToken);

    /// <summary>Takes one kind of work for the caller; null when another holds it longer than the wait.</summary>
    /// <param name="work">The work.</param>
    /// <param name="cancellationToken">Token to cancel the wait.</param>
    Task<IAsyncDisposable?> TryAcquireAsync(AutomationWorkType work, CancellationToken cancellationToken);

    /// <summary>Lists the draft announcing each announced story, by the story's address.</summary>
    Task<IReadOnlyDictionary<string, string>> GetAnnouncedStoriesAsync(CancellationToken cancellationToken);

    /// <summary>Records the draft that announces a story; a later draft replaces it.</summary>
    Task AnnounceStoryAsync(string link, string draftId, CancellationToken cancellationToken);
}
