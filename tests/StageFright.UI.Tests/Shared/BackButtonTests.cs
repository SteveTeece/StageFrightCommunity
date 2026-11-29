using Bunit;
using StageFright.UI.Shared;

namespace StageFright.UI.Tests.Shared;

/// <summary>
/// bUnit tests for BackButton — the one "back to the list" link every drill-down view
/// renders (issue #402): a single outline-secondary link to the given list page, carrying
/// the given localised text and the ".back-button" class page tests locate it by.
/// </summary>
public class BackButtonTests : LocalizedTestContext
{
    [Fact]
    public void Should_RenderOneLinkToHrefWithText_When_Rendered()
    {
        var cut = Render<BackButton>(p => p
            .Add(x => x.Href, "/members")
            .Add(x => x.Text, "Back to Members"));

        var link = Assert.Single(cut.FindAll("a"));
        Assert.Equal("/members", link.GetAttribute("href"));
        Assert.Equal("Back to Members", link.TextContent.Trim());
        Assert.Contains("back-button", link.ClassList);
        Assert.Contains("btn-outline-secondary", link.ClassList);
    }

    [Fact]
    public void Should_WrapLinkInSpacedRow_When_Rendered()
    {
        var cut = Render<BackButton>(p => p
            .Add(x => x.Href, "/organisations")
            .Add(x => x.Text, "Back to Organisations"));

        var row = cut.Find("div.back-button-row");
        Assert.Contains("mb-2", row.ClassList);
        Assert.NotNull(row.QuerySelector("a.back-button"));
    }
}
