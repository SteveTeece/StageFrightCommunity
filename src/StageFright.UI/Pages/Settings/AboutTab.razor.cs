using System.Runtime.InteropServices;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using StageFright.Core;
using StageFright.Core.Contracts;
using StageFright.Core.Localization;
using StageFright.Core.Modules.Settings.Backup;
using StageFright.UI.Resources.Strings;
using StageFright.UI.Shared;

namespace StageFright.UI.Pages.Settings;

/// <summary>
/// Settings → About (issue #395): the application's version, backup file format, runtime,
/// operating system, licence and source-code link. Always the last tab on the Settings page.
/// Also hosts "Erase all data": after a confirmation dialog it deletes the whole database and
/// restarts the app into the first-run setup.
/// </summary>
public partial class AboutTab : ComponentBase
{
    /// <summary>The project's source-code repository, linked from the tab.</summary>
    public const string ProjectUrl = "https://github.com/SteveTeece/StageFrightCommunity";

    [Inject] private IStringLocalizer<SettingsResource> L { get; set; } = null!;
    [Inject] private IStringLocalizer<SharedResource> Shared { get; set; } = null!;
    [Inject] private ILocalizer Loc { get; set; } = null!;
    [Inject] private IDatabaseResetService DatabaseReset { get; set; } = null!;
    [Inject] private NavigationManager Nav { get; set; } = null!;
    [Inject] private ILogger<AboutTab> Logger { get; set; } = null!;

    private bool _showEraseDialog;
    private bool _erasing;
    private string? _eraseError;

    private void OpenEraseDialog()
    {
        _eraseError = null;
        _showEraseDialog = true;
    }

    private void CloseEraseDialog() => _showEraseDialog = false;

    /// <summary>
    /// Erases all data, then reloads the app. The reload starts a fresh UI session with new
    /// services, and with no settings and no language preference left it begins the first-run
    /// flow (language, restore, setup wizard) — the in-app equivalent of restarting.
    /// </summary>
    private async Task EraseAllDataAsync()
    {
        _erasing = true;
        _eraseError = null;

        try
        {
            await DatabaseReset.EraseAllDataAsync();
            Nav.NavigateTo("/", forceLoad: true);
        }
        catch (Exception ex)
        {
            Logger.LogError(ex, "Unexpected error in {Operation}", "AboutTab.EraseAllDataAsync");
            _eraseError = Loc.Get<SettingsResource>("Settings_About_EraseError", ErrorDetail.For(ex, Loc));
            _erasing = false;
        }
    }

    private static string Version => ApplicationVersionInfo.Current;

    private static string BackupFormatVersion => BackupSchema.CurrentSchemaVersion;

    private static string Runtime => RuntimeInformation.FrameworkDescription;

    private static string OsDescription => RuntimeInformation.OSDescription;
}
