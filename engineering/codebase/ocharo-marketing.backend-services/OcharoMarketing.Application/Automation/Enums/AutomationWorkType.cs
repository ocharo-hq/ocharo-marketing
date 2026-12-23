namespace OcharoMarketing.Application.Automation.Enums;

/// <summary>Refers to the automation work only one caller may do at a time.</summary>
public enum AutomationWorkType
{
    /// <summary>Refers to planning approved drafts into free posting slots.</summary>
    SlotFill,

    /// <summary>Refers to syncing the catalogue and drafting its new products.</summary>
    CatalogueSync,
}
