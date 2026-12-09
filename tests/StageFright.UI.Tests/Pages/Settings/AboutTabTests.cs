using System.Runtime.InteropServices;
using Bunit;
using Bunit.TestDoubles;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using StageFright.Core;
using StageFright.Core.Contracts;
using StageFright.Core.Exceptions;
using StageFright.Core.Modules.Settings.Backup;
using StageFright.UI.Pages.Settings;

namespace StageFright.UI.Tests.Pages.Settings;

/// <summary>
/// bUnit tests for the Settings → About tab (issue #395): it shows the running build's version,
/// the backup file format version, the .NET runtime, the operating system, the licence and a
/// link to the project's source code.
/// </summary>
public class AboutTabTests : LocalizedTestContext
{
    private readonly IDatabaseResetService _databaseReset = Substitute.For<IDatabaseResetService>();

    public AboutTabTests()
    {
        Services.AddSingleton(_databaseReset);
    }

    [Fact]
    public void Should_ShowEraseButtonButNoDialog_When_Rendered()
    {
        var cut = Render<AboutTab>();

        Assert.Equal("Erase all data…", cut.Find("#erase-all-data").TextContent.Trim());
        Assert.Empty(cut.FindAll("#erase-all-data-dialog"));
    }

    [Fact]
    public void Should_OpenWarningDialog_When_EraseButtonClicked()
    {
        var cut = Render<AboutTab>();

        cut.Find("#erase-all-data").Click();

        var dialog = cut.Find("#erase-all-data-dialog");
        Assert.Equal("alertdialog", dialog.GetAttribute("role"));
        Assert.Equal("Erase all data?", cut.Find("#erase-all-data-title").TextContent);
        Assert.Contains("permanently delete ALL of your data", cut.Find("#erase-all-data-warning").TextContent);
        Assert.Contains("cannot be undone", cut.Find("#erase-all-data-warning").TextContent);
        Assert.Contains("create a backup first", dialog.TextContent);
        Assert.Contains("first-run setup begins again", dialog.TextContent);
        Assert.Equal("Yes, erase all data", cut.Find("#erase-all-data-confirm").TextContent.Trim());
        _databaseReset.DidNotReceive().EraseAllDataAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public void Should_CloseDialogWithoutErasing_When_Cancelled()
    {
        var cut = Render<AboutTab>();
        cut.Find("#erase-all-data").Click();

        cut.Find("#erase-all-data-cancel").Click();

        Assert.Empty(cut.FindAll("#erase-all-data-dialog"));
        _databaseReset.DidNotReceive().EraseAllDataAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public void Should_CloseDialogWithoutErasing_When_CloseButtonClicked()
    {
        var cut = Render<AboutTab>();
        cut.Find("#erase-all-data").Click();

        cut.Find("#erase-all-data-dialog .btn-close").Click();

        Assert.Empty(cut.FindAll("#erase-all-data-dialog"));
        _databaseReset.DidNotReceive().EraseAllDataAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public void Should_EraseAllDataAndReloadApp_When_Confirmed()
    {
        var nav = Services.GetRequiredService<BunitNavigationManager>();
        var cut = Render<AboutTab>();
        cut.Find("#erase-all-data").Click();

        cut.Find("#erase-all-data-confirm").Click();

        _databaseReset.Received(1).EraseAllDataAsync(Arg.Any<CancellationToken>());
        var navigation = nav.History.First();
        Assert.Equal("/", navigation.Uri);
        Assert.True(navigation.Options.ForceLoad);
    }

    [Fact]
    public void Should_ShowErrorAndStayOnPage_When_EraseFails()
    {
        _databaseReset.EraseAllDataAsync(Arg.Any<CancellationToken>())
            .ThrowsAsync(new DataAccessException("Failed to erase the database: file is locked", "Database", "RecreateAsync"));
        var nav = Services.GetRequiredService<BunitNavigationManager>();
        var cut = Render<AboutTab>();
        cut.Find("#erase-all-data").Click();

        cut.Find("#erase-all-data-confirm").Click();

        Assert.Equal("The data could not be erased: Failed to erase the database: file is locked",
            cut.Find("#erase-all-data-error").TextContent);
        Assert.Empty(nav.History);
        Assert.False(cut.Find("#erase-all-data-confirm").HasAttribute("disabled"));
        Assert.False(cut.Find("#erase-all-data-cancel").HasAttribute("disabled"));
    }

    [Fact]
    public void Should_ShowGenericError_When_EraseFailsUnexpectedly()
    {
        _databaseReset.EraseAllDataAsync(Arg.Any<CancellationToken>())
            .ThrowsAsync(new InvalidOperationException("raw framework text"));
        var cut = Render<AboutTab>();
        cut.Find("#erase-all-data").Click();

        cut.Find("#erase-all-data-confirm").Click();

        var error = cut.Find("#erase-all-data-error").TextContent;
        Assert.StartsWith("The data could not be erased: ", error);
        Assert.DoesNotContain("raw framework text", error);
    }

    [Fact]
    public void Should_ClearPreviousError_When_DialogReopened()
    {
        _databaseReset.EraseAllDataAsync(Arg.Any<CancellationToken>())
            .ThrowsAsync(new InvalidOperationException("boom"));
        var cut = Render<AboutTab>();
        cut.Find("#erase-all-data").Click();
        cut.Find("#erase-all-data-confirm").Click();
        cut.Find("#erase-all-data-cancel").Click();

        cut.Find("#erase-all-data").Click();

        Assert.Empty(cut.FindAll("#erase-all-data-error"));
    }

    [Fact]
    public void Should_ShowLocalisedHeadingAndDescription_When_Rendered()
    {
        var cut = Render<AboutTab>();

        Assert.Equal("About StageFright Community", cut.Find("h2").TextContent);
        Assert.Contains("community performing arts groups", cut.Markup);
    }

    [Fact]
    public void Should_ShowRunningBuildVersion_When_Rendered()
    {
        var cut = Render<AboutTab>();

        Assert.Equal(ApplicationVersionInfo.Current, cut.Find("#about-version").TextContent);
    }

    [Fact]
    public void Should_ShowCurrentBackupFormatVersion_When_Rendered()
    {
        var cut = Render<AboutTab>();

        Assert.Equal(BackupSchema.CurrentSchemaVersion, cut.Find("#about-backup-format").TextContent);
    }

    [Fact]
    public void Should_ShowRuntimeAndOperatingSystem_When_Rendered()
    {
        var cut = Render<AboutTab>();

        Assert.Equal(RuntimeInformation.FrameworkDescription, cut.Find("#about-runtime").TextContent);
        Assert.Equal(RuntimeInformation.OSDescription, cut.Find("#about-os").TextContent);
    }

    [Fact]
    public void Should_LabelEveryValue_When_Rendered()
    {
        var cut = Render<AboutTab>();

        var labels = cut.FindAll("dt").Select(dt => dt.TextContent).ToList();

        Assert.Equal(
            ["Version", "Backup file format", ".NET runtime", "Operating system", "Source code"],
            labels);
    }

    [Fact]
    public void Should_LinkToProjectSourceInNewWindow_When_Rendered()
    {
        var cut = Render<AboutTab>();

        var link = cut.Find("#about-source-link");
        Assert.Equal(AboutTab.ProjectUrl, link.GetAttribute("href"));
        Assert.Equal(AboutTab.ProjectUrl, link.TextContent);
        Assert.Equal("_blank", link.GetAttribute("target"));
        Assert.Equal("noopener noreferrer", link.GetAttribute("rel"));
    }

    [Fact]
    public void Should_ShowApacheLicence_When_Rendered()
    {
        var cut = Render<AboutTab>();

        Assert.Equal("Released under the Apache License, Version 2.0.", cut.Find("#about-licence").TextContent);
    }
}
