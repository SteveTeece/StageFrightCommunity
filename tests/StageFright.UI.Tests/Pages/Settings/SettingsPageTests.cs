using System.Reflection;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using StageFright.Core.Contracts;
using StageFright.Plugins.Contracts;
using StageFright.UI.Pages.Settings;
using AppSettings = StageFright.Core.Entities.Settings;

namespace StageFright.UI.Tests.Pages.Settings;

/// <summary>
/// Tests for SettingsPage after inserting the "Sales Tax" tab (FR-118): tab order in the
/// rendered markup, and the DefaultTabIndex/lazy-render-flag switch logic driven by the
/// `?tab=` query key. The switch logic is verified by invoking OnInitialized directly via
/// reflection, since [SupplyParameterFromQuery] binding requires the full Router pipeline
/// that bUnit doesn't host for a bare component render.
/// </summary>
public class SettingsPageTests : LocalizedTestContext
{
    private readonly ISettingsService _settingsService = Substitute.For<ISettingsService>();

    public SettingsPageTests()
    {
        Services.AddSingleton(_settingsService);
        Services.AddSingleton(Substitute.For<IDatabaseResetService>());
        Services.AddSingleton<IEnumerable<ISettingsTabProvider>>(Array.Empty<ISettingsTabProvider>());
        _settingsService.GetAsync(Arg.Any<CancellationToken>())
            .Returns(new AppSettings
            {
                Id = Guid.NewGuid(),
                OrganizationName = "Test Org",
                AnnualFee = 75m,
                AttendanceFee = 5m,
                MembershipRenewalMonth = 1
            });
    }

    [Fact]
    public void SalesTaxTab_RendersImmediatelyAfterGeneral()
    {
        JSInterop.SetupVoid("window.blazorBootstrap.tabs.initialize", _ => true);

        var cut = Render<SettingsPage>();

        var generalIndex = cut.Markup.IndexOf("General", StringComparison.Ordinal);
        var taxIndex = cut.Markup.IndexOf("Sales Tax", StringComparison.Ordinal);
        var eventTypesIndex = cut.Markup.IndexOf("Event Types", StringComparison.Ordinal);

        Assert.True(generalIndex >= 0);
        Assert.True(taxIndex > generalIndex);
        Assert.True(eventTypesIndex > taxIndex);
    }

    [Theory]
    [InlineData(null, 0)]
    [InlineData("general", 0)]
    [InlineData("tax", 1)]
    [InlineData("event-types", 2)]
    [InlineData("backup", 3)]
    [InlineData("committee", 4)]
    [InlineData("about", 5)]
    [InlineData("ABOUT", 5)]
    [InlineData("no-such-tab", 0)]
    public void OnInitialized_SetsDefaultTabIndex_FromTabQuery(string? tabQuery, int expectedIndex)
    {
        var page = CreateUninitializedPage(tabQuery);

        InvokeOnInitialized(page);

        Assert.Equal(expectedIndex, GetPrivateProperty<int>(page, "DefaultTabIndex"));
    }

    [Fact]
    public void Should_IndexAboutAfterPluginTabs_When_TabQueryIsAboutAndPluginTabsExist()
    {
        var page = CreateUninitializedPage("about", CreatePluginTab("plugin-a", "Plugin A"), CreatePluginTab("plugin-b", "Plugin B"));

        InvokeOnInitialized(page);

        Assert.Equal(7, GetPrivateProperty<int>(page, "DefaultTabIndex"));
    }

    [Fact]
    public void Should_ShowOnlyAboutTab_When_TabQueryIsAbout()
    {
        var page = CreateUninitializedPage("about");
        InvokeOnInitialized(page);

        Assert.False(GetInternalField(page, "GeneralShown"));
        Assert.False(GetInternalField(page, "TaxShown"));
        Assert.False(GetInternalField(page, "EventTypesShown"));
        Assert.False(GetInternalField(page, "BackupShown"));
        Assert.False(GetInternalField(page, "CommitteeShown"));
        Assert.True(GetInternalField(page, "AboutShown"));
    }

    [Fact]
    public void Should_RenderAboutAsLastTab_When_NoPluginTabs()
    {
        JSInterop.SetupVoid("window.blazorBootstrap.tabs.initialize", _ => true);

        var cut = Render<SettingsPage>();

        var titles = cut.FindAll(".nav-link").Select(l => l.TextContent.Trim()).ToList();
        Assert.Equal(["General", "Sales Tax", "Event Types", "Backup & Restore", "Committee", "About"], titles);
    }

    [Fact]
    public void Should_RenderAboutAfterPluginTabs_When_PluginTabsExist()
    {
        JSInterop.SetupVoid("window.blazorBootstrap.tabs.initialize", _ => true);
        Services.AddSingleton<IEnumerable<ISettingsTabProvider>>([CreatePluginTab("plugin-a", "Plugin A")]);

        var cut = Render<SettingsPage>();

        var titles = cut.FindAll(".nav-link").Select(l => l.TextContent.Trim()).ToList();
        Assert.Equal("Plugin A", titles[^2]);
        Assert.Equal("About", titles[^1]);
    }

    [Fact]
    public void Should_RenderAboutContentAndUpdateUrl_When_AboutTabClicked()
    {
        JSInterop.SetupVoid("window.blazorBootstrap.tabs.initialize", _ => true);
        JSInterop.SetupVoid("window.blazorBootstrap.tabs.show", _ => true);
        var cut = Render<SettingsPage>();
        Assert.Empty(cut.FindAll("#about-version"));

        cut.FindAll(".nav-link").Single(l => l.TextContent.Trim() == "About").Click();

        Assert.NotEmpty(cut.FindAll("#about-version"));
        Assert.EndsWith("/settings?tab=about", Services.GetRequiredService<Microsoft.AspNetCore.Components.NavigationManager>().Uri);
    }

    [Fact]
    public void OnInitialized_ShowsOnlyGeneralTab_ByDefault()
    {
        var page = CreateUninitializedPage(null);
        InvokeOnInitialized(page);

        Assert.True(GetInternalField(page, "GeneralShown"));
        Assert.False(GetInternalField(page, "TaxShown"));
        Assert.False(GetInternalField(page, "EventTypesShown"));
        Assert.False(GetInternalField(page, "BackupShown"));
    }

    [Fact]
    public void OnInitialized_ShowsOnlyTaxTab_WhenTabQueryIsTax()
    {
        var page = CreateUninitializedPage("tax");
        InvokeOnInitialized(page);

        Assert.False(GetInternalField(page, "GeneralShown"));
        Assert.True(GetInternalField(page, "TaxShown"));
        Assert.False(GetInternalField(page, "EventTypesShown"));
        Assert.False(GetInternalField(page, "BackupShown"));
    }

    [Fact]
    public void OnInitialized_ShowsOnlyEventTypesTab_WhenTabQueryIsEventTypes()
    {
        var page = CreateUninitializedPage("event-types");
        InvokeOnInitialized(page);

        Assert.False(GetInternalField(page, "GeneralShown"));
        Assert.False(GetInternalField(page, "TaxShown"));
        Assert.True(GetInternalField(page, "EventTypesShown"));
        Assert.False(GetInternalField(page, "BackupShown"));
    }

    [Fact]
    public void OnInitialized_ShowsOnlyBackupTab_WhenTabQueryIsBackup()
    {
        var page = CreateUninitializedPage("backup");
        InvokeOnInitialized(page);

        Assert.False(GetInternalField(page, "GeneralShown"));
        Assert.False(GetInternalField(page, "TaxShown"));
        Assert.False(GetInternalField(page, "EventTypesShown"));
        Assert.True(GetInternalField(page, "BackupShown"));
    }

    // --- Reflection helpers: [SupplyParameterFromQuery]/[Inject] properties are private,
    // and there's no Router pipeline in a bare bUnit render to populate TabQuery from the URL. ---

    private static ISettingsTabProvider CreatePluginTab(string key, string title)
    {
        var tab = Substitute.For<ISettingsTabProvider>();
        tab.TabKey.Returns(key);
        tab.TabTitle.Returns(title);
        tab.DisplayOrder.Returns(100);
        tab.SettingsComponentType.Returns(typeof(EmptyPluginTab));
        return tab;
    }

    private static SettingsPage CreateUninitializedPage(string? tabQuery, params ISettingsTabProvider[] pluginTabs)
    {
        var page = new SettingsPage();
        var type = typeof(SettingsPage);

        type.GetProperty("TabQuery", BindingFlags.NonPublic | BindingFlags.Instance)!
            .SetValue(page, tabQuery);
        type.GetProperty("TabProviders", BindingFlags.NonPublic | BindingFlags.Instance)!
            .SetValue(page, pluginTabs);
        type.GetProperty("Logger", BindingFlags.NonPublic | BindingFlags.Instance)!
            .SetValue(page, NullLogger<SettingsPage>.Instance);

        return page;
    }

    private static void InvokeOnInitialized(SettingsPage page) =>
        typeof(SettingsPage).GetMethod("OnInitialized", BindingFlags.NonPublic | BindingFlags.Instance)!
            .Invoke(page, null);

    private static T GetPrivateProperty<T>(SettingsPage page, string name) =>
        (T)typeof(SettingsPage).GetProperty(name, BindingFlags.NonPublic | BindingFlags.Instance)!
            .GetValue(page)!;

    private static bool GetInternalField(SettingsPage page, string name) =>
        (bool)typeof(SettingsPage).GetField(name, BindingFlags.NonPublic | BindingFlags.Instance)!
            .GetValue(page)!;

    /// <summary>A plugin settings tab with no content, for tab-order tests.</summary>
    private sealed class EmptyPluginTab : Microsoft.AspNetCore.Components.ComponentBase
    {
    }
}
