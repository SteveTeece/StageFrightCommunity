using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using StageFright.Plugins.Contracts;
using StageFright.UI.Resources.Strings;

namespace StageFright.UI.Pages.Settings;

public partial class SettingsPage : ComponentBase
{
    [SupplyParameterFromQuery(Name = "tab")]
    private string? TabQuery { get; set; }

    [Inject] private NavigationManager Nav { get; set; } = null!;
    [Inject] private IEnumerable<ISettingsTabProvider> TabProviders { get; set; } = null!;
    [Inject] private ILogger<SettingsPage> Logger { get; set; } = null!;
    [Inject] private IStringLocalizer<SettingsResource> L { get; set; } = null!;

    private int DefaultTabIndex { get; set; }
    private IReadOnlyList<ISettingsTabProvider> PluginTabs { get; set; } = Array.Empty<ISettingsTabProvider>();

    // Lazy-render flags: each tab's content is only instantiated when the tab is first shown.
    // This prevents multiple tab components from accessing the shared DbContext concurrently.
    internal bool GeneralShown;
    internal bool TaxShown;
    internal bool EventTypesShown;
    internal bool BackupShown;
    internal bool CommitteeShown;
    internal bool AboutShown;

    // The five built-in tabs before the plugin tabs; About follows the plugin tabs.
    private const int BuiltInTabCount = 5;

    protected override void OnInitialized()
    {
        Logger.LogInformation("SettingsPage.OnInitialized start. TabQuery={TabQuery}", TabQuery);
        try
        {
            Logger.LogDebug("SettingsPage: resolving plugin tab providers");
            PluginTabs = TabProviders.OrderBy(t => t.DisplayOrder).ToList();
            Logger.LogDebug("SettingsPage: resolved {Count} plugin tab provider(s)", PluginTabs.Count);

            // The Categories tab is retired — chart-of-accounts management lives at /finance/accounts.
            DefaultTabIndex = TabQuery?.ToLowerInvariant() switch
            {
                "tax" => 1,
                "event-types" => 2,
                "backup" => 3,
                "committee" => 4,
                "about" => BuiltInTabCount + PluginTabs.Count,
                _ => 0
            };
            Logger.LogDebug("SettingsPage: DefaultTabIndex={DefaultTabIndex}", DefaultTabIndex);

            // Eagerly show only the default-active tab; all others render lazily on first click.
            switch (DefaultTabIndex)
            {
                case 1: TaxShown = true; break;
                case 2: EventTypesShown = true; break;
                case 3: BackupShown = true; break;
                case 4: CommitteeShown = true; break;
                case 0: GeneralShown = true; break;
                default: AboutShown = true; break;
            }

            Logger.LogInformation("SettingsPage.OnInitialized complete. DefaultTabIndex={DefaultTabIndex} GeneralShown={GeneralShown}", DefaultTabIndex, GeneralShown);
        }
        catch (Exception ex)
        {
            Logger.LogError(ex, "SettingsPage.OnInitialized threw an unhandled exception");
            throw;
        }
    }

    // OnClick fires synchronously from the user gesture before the Bootstrap animation
    // begins, making it far more reliable than OnShown (which fires via a JS transition
    // callback that can be missed in the MAUI WebView). Blazor automatically calls
    // StateHasChanged after an EventCallback, so no manual call is needed.
    internal void OnGeneralClicked()    { GeneralShown    = true; NavToTab("general"); }
    internal void OnTaxClicked()        { TaxShown        = true; NavToTab("tax"); }
    internal void OnEventTypesClicked() { EventTypesShown = true; NavToTab("event-types"); }
    internal void OnBackupClicked()     { BackupShown     = true; NavToTab("backup"); }
    internal void OnCommitteeClicked()  { CommitteeShown  = true; NavToTab("committee"); }
    internal void OnAboutClicked()      { AboutShown      = true; NavToTab("about"); }

    private void NavToTab(string key) =>
        Nav.NavigateTo($"/settings?tab={key}", replace: true);
}
