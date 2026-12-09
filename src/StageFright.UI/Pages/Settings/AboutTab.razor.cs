using System.Runtime.InteropServices;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.Localization;
using StageFright.Core;
using StageFright.Core.Modules.Settings.Backup;
using StageFright.UI.Resources.Strings;

namespace StageFright.UI.Pages.Settings;

/// <summary>
/// Settings → About (issue #395): the application's version, backup file format, runtime,
/// operating system, licence and source-code link. Always the last tab on the Settings page.
/// Read-only; it touches no data.
/// </summary>
public partial class AboutTab : ComponentBase
{
    /// <summary>The project's source-code repository, linked from the tab.</summary>
    public const string ProjectUrl = "https://github.com/SteveTeece/StageFrightCommunity";

    [Inject] private IStringLocalizer<SettingsResource> L { get; set; } = null!;

    private static string Version => ApplicationVersionInfo.Current;

    private static string BackupFormatVersion => BackupSchema.CurrentSchemaVersion;

    private static string Runtime => RuntimeInformation.FrameworkDescription;

    private static string OsDescription => RuntimeInformation.OSDescription;
}
