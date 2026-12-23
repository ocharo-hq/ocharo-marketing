namespace OcharoMarketing.Application.Core.Constants;

/// <summary>Holds how many records of each kind the whole-workspace read answers with at most.</summary>
public static class WorkspaceConstants
{
    /// <summary>The most drafts, beside those of the listed plans.</summary>
    public const int MaximumDrafts = 300;

    /// <summary>The most plans, latest in time first, so coming ones always stay in.</summary>
    public const int MaximumSchedules = 400;

    /// <summary>The most finished generation jobs, beside every waiting or running one.</summary>
    public const int MaximumJobs = 200;

    /// <summary>The most assets, beside those the listed products, drafts and jobs name.</summary>
    public const int MaximumAssets = 300;
}
