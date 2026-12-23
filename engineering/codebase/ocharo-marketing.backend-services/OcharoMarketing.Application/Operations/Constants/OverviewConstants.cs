namespace OcharoMarketing.Application.Operations.Constants;

/// <summary>Holds how many records each list of the operations overview carries at most.</summary>
public static class OverviewConstants
{
    /// <summary>The most plans or deliveries that need attention.</summary>
    public const int MaximumAttention = 100;

    /// <summary>The most recorded engagement observations.</summary>
    public const int MaximumObservations = 200;

    /// <summary>The most published plans whose metrics one read answers with.</summary>
    public const int MaximumMetricPlans = 200;

    /// <summary>The most past metric snapshots of a plan in a read of many plans.</summary>
    public const int MaximumMetricHistory = 20;
}
