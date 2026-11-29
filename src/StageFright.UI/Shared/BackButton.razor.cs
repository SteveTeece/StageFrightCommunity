using Microsoft.AspNetCore.Components;

namespace StageFright.UI.Shared;

/// <summary>
/// The one "back to the list" link every drill-down view renders (issue #402) — a record
/// opened from a list (a member, an organisation, an event, a deposit, a reconciliation…)
/// shows it as the first element on the page, in every state (loading, not found, error,
/// loaded), so the way back is always in the same place. Add and edit forms don't use it;
/// their own Cancel action is the way out.
/// </summary>
public partial class BackButton : ComponentBase
{
    /// <summary>The list page to return to, e.g. <c>/members</c>.</summary>
    [Parameter, EditorRequired] public string Href { get; set; } = string.Empty;

    /// <summary>Localised button text, e.g. "Back to Members".</summary>
    [Parameter, EditorRequired] public string Text { get; set; } = string.Empty;
}
