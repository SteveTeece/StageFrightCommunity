using System.Xml.Linq;

namespace StageFright.Core.Tests;

/// <summary>
/// The Mac Catalyst app bundle once shipped without QuestPDF's Lato font and native libraries: the Mac
/// bundler drops files it can't classify with at most a warning, and QuestPDF ships its native engine
/// only for osx-* runtime identifiers. These tests guard the fix in StageFright.App.csproj and the CI
/// check that fails a Mac build missing those files. Neither can be exercised on Windows, so they read
/// the project, workflow and script files.
/// </summary>
public class MacCatalystBundleTests
{
    private const string TargetName = "_BundleQuestPdfForMacCatalyst";

    [Fact]
    public void Should_RunBeforeMacBundleLayout_When_QuestPdfBundleTargetRead()
    {
        var target = BundleTarget();

        Assert.Equal("_ComputePublishLocation", (string?)target.Attribute("BeforeTargets"));
        var condition = (string?)target.Attribute("Condition") ?? string.Empty;
        Assert.Contains("'maccatalyst'", condition);
        Assert.Contains("'$(RuntimeIdentifiers)' == ''", condition);
    }

    [Fact]
    public void Should_BundleLatoFontWithAssemblies_When_QuestPdfBundleTargetRead()
    {
        var fontItem = PublishItems().Single(i => ((string?)i.Attribute("Condition") ?? string.Empty).Contains("LatoFont"));

        Assert.Equal("Assembly", fontItem.Element("PublishFolderType")?.Value);
    }

    [Fact]
    public void Should_AddBothNativeLibrariesAsDynamicLibraries_When_QuestPdfBundleTargetRead()
    {
        var target = BundleTarget();
        var nativeItems = PublishItems().Where(i => i.Attribute("Include") is not null).ToList();
        var nativeDir = target.Element("PropertyGroup")!.Element("_QuestPdfNativeDir")!.Value;

        Assert.Equal(2, nativeItems.Count);
        foreach (var library in new[] { "libQuestPdfSkia.dylib", "libqpdf.dylib" })
        {
            var item = nativeItems.Single(i => (string)i.Attribute("Include")! == "$(_QuestPdfNativeDir)" + library);
            Assert.Equal(library, item.Element("RelativePath")?.Value);
            Assert.Equal("DynamicLibrary", item.Element("PublishFolderType")?.Value);
        }
        Assert.Contains("$(PkgQuestPDF)/runtimes/", nativeDir);
        Assert.Contains("Replace('maccatalyst', 'osx')", nativeDir);
    }

    // Inside a target, an item whose metadata refers to its own item type's metadata (e.g.
    // RelativePath = %(Filename)%(Extension)) batches over every existing ResolvedFileToPublish item, so
    // each dylib was added hundreds of times and the Mac SDK's parallel install_name_tool runs failed
    // the Release publish (beta pre-release run 48483313831).
    [Fact]
    public void Should_NotReferenceItemMetadata_When_NativeLibraryItemsAdded()
    {
        var nativeItems = PublishItems().Where(i => i.Attribute("Include") is not null);

        foreach (var item in nativeItems)
        {
            Assert.DoesNotContain("%(", item.ToString());
        }
    }

    [Fact]
    public void Should_FailBuild_When_QuestPdfNativeLibrariesAreMissing()
    {
        var error = BundleTarget().Element("Error");

        Assert.NotNull(error);
        var condition = (string?)error!.Attribute("Condition") ?? string.Empty;
        Assert.Contains("libQuestPdfSkia.dylib", condition);
        Assert.Contains("libqpdf.dylib", condition);
    }

    [Fact]
    public void Should_GenerateQuestPdfPathProperty_When_AppProjectRead()
    {
        var reference = AppProject().Descendants("PackageReference")
            .Single(r => (string?)r.Attribute("Include") == "QuestPDF");

        Assert.Equal("true", (string?)reference.Attribute("GeneratePathProperty"));
        Assert.Null(reference.Attribute("Version"));
    }

    [Theory]
    [InlineData("beta-pre-release.yml")]
    [InlineData("debug-pre-release.yml")]
    public void Should_VerifyMacBundle_When_PreReleaseWorkflowRead(string workflow)
    {
        var text = File.ReadAllText(Path.Combine(RepoRoot(), ".github", "workflows", workflow));

        Assert.Contains("bash scripts/verify-mac-bundle.sh", text);
    }

    [Theory]
    [InlineData("LatoFont/Lato-Regular.ttf")]
    [InlineData("LatoFont/OFL.txt")]
    [InlineData("libQuestPdfSkia.dylib")]
    [InlineData("libqpdf.dylib")]
    [InlineData("x86_64 arm64")]
    public void Should_CheckQuestPdfFile_When_VerifyScriptRead(string expected)
    {
        var script = File.ReadAllText(Path.Combine(RepoRoot(), "scripts", "verify-mac-bundle.sh"));

        Assert.Contains(expected, script);
        Assert.Contains("Contents/MonoBundle", script);
    }

    private static XElement BundleTarget() =>
        AppProject().Descendants("Target").Single(t => (string?)t.Attribute("Name") == TargetName);

    private static List<XElement> PublishItems() =>
        BundleTarget().Element("ItemGroup")!.Elements("ResolvedFileToPublish").ToList();

    private static XDocument AppProject() =>
        XDocument.Load(Path.Combine(RepoRoot(), "src", "StageFright.App", "StageFright.App.csproj"));

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "StageFrightCommunity.slnx")))
            dir = dir.Parent;
        return dir?.FullName
            ?? throw new InvalidOperationException("Could not locate StageFrightCommunity.slnx above " + AppContext.BaseDirectory);
    }
}
