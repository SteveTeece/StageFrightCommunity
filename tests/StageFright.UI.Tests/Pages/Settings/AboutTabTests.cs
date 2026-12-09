using System.Runtime.InteropServices;
using Bunit;
using StageFright.Core;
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
