using Microsoft.AspNetCore.Components;
using StageFright.Core.Contracts;
using StageFright.Core.Enums;

namespace StageFright.UI.Layout;

/// <summary>
/// Cascading component that owns the current UI theme.
/// Wraps content in an element with data-bs-theme="light"|"dark" so Bootstrap 5.3
/// applies the correct colour scheme to all descendants.
/// On mount the app adopts the OS/device light-or-dark preference (issue #406), whether or
/// not setup is complete. Only when the OS reports no preference does it use the theme
/// saved in Settings, and Dark when there is no Settings row either.
/// ToggleAsync switches the theme for the running session and saves it to Settings.
/// </summary>
public partial class ThemeProvider : ComponentBase
{
    [Inject] private ISettingsService SettingsService { get; set; } = null!;
    [Inject] private IDeviceThemePreferenceProvider DeviceThemePreferenceProvider { get; set; } = null!;

    [Parameter] public RenderFragment? ChildContent { get; set; }

    private Theme _currentTheme = Theme.Dark;

    /// <summary>The active theme — read by ShellLayout, GeneralSettingsTab, and SetupWizard.</summary>
    public Theme CurrentTheme => _currentTheme;

    protected override async Task OnInitializedAsync()
    {
        _currentTheme = DeviceTheme() ?? await SavedThemeAsync();
    }

    private Theme? DeviceTheme()
    {
        try
        {
            return DeviceThemePreferenceProvider.GetPreference() switch
            {
                PlatformThemePreference.Light => Theme.Light,
                PlatformThemePreference.Dark => Theme.Dark,
                _ => null
            };
        }
        catch (Exception)
        {
            return null;
        }
    }

    private async Task<Theme> SavedThemeAsync()
    {
        try
        {
            var settings = await SettingsService.GetAsync();
            return settings?.Theme ?? Theme.Dark;
        }
        catch (Exception)
        {
            return Theme.Dark;
        }
    }

    /// <summary>
    /// Toggles the theme between Light and Dark, persists the choice to Settings,
    /// and triggers a re-render so all cascaded consumers update.
    /// </summary>
    public async Task ToggleAsync()
    {
        _currentTheme = _currentTheme == Theme.Light ? Theme.Dark : Theme.Light;

        var settings = await SettingsService.GetAsync();
        if (settings is not null)
        {
            settings.Theme = _currentTheme;
            await SettingsService.SaveAsync(settings);
        }

        StateHasChanged();
    }
}
