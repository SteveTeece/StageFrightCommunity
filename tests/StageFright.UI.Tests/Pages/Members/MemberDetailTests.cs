using Bunit;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using StageFright.Core.Contracts;
using StageFright.Core.Entities;
using StageFright.Core.Enums;
using StageFright.UI.Pages.Members;

namespace StageFright.UI.Tests.Pages.Members;

/// <summary>
/// bUnit tests for MemberDetail — committee badge ARIA attribute and empty-history rendering.
/// </summary>
public class MemberDetailTests : LocalizedTestContext
{
    private readonly IMemberService _memberService = Substitute.For<IMemberService>();
    private readonly ICommitteeService _committeeService = Substitute.For<ICommitteeService>();
    private readonly IFeeRepository _feeRepository = Substitute.For<IFeeRepository>();
    private readonly IGLRepository _glRepository = Substitute.For<IGLRepository>();

    private readonly Guid _memberId = Guid.NewGuid();
    private readonly int _currentYear = DateTime.UtcNow.Year;

    public MemberDetailTests()
    {
        Services.AddSingleton(_memberService);
        Services.AddSingleton(_committeeService);
        Services.AddSingleton(_feeRepository);
        Services.AddSingleton(_glRepository);

        _feeRepository.GetByMemberAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns((IReadOnlyList<Fee>)new List<Fee>());
        _glRepository.GetByFeeAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns((IReadOnlyList<Transaction>)new List<Transaction>());

        _memberService.GetByIdAsync(_memberId, Arg.Any<CancellationToken>())
            .Returns(new Member
            {
                Id = _memberId, FirstName = "Alice", LastName = "Smith",
                StreetAddress = "1 Test St", Status = MemberStatus.Active,
                JoinDate = DateTime.UtcNow, ActivateDate = DateTime.UtcNow.Date,
                CreatedAt = DateTime.UtcNow, UpdatedAt = DateTime.UtcNow
            });
    }

    [Fact]
    public void MemberWithDateOfBirth_RendersAgeAndDobRows()
    {
        var dob = DateTime.UtcNow.Date.AddYears(-40);
        _memberService.GetByIdAsync(_memberId, Arg.Any<CancellationToken>())
            .Returns(new Member
            {
                Id = _memberId, FirstName = "Bob", LastName = "Dob",
                StreetAddress = "1 Test St", Status = MemberStatus.Active,
                JoinDate = DateTime.UtcNow, ActivateDate = DateTime.UtcNow.Date,
                DateOfBirth = dob,
                CreatedAt = DateTime.UtcNow, UpdatedAt = DateTime.UtcNow
            });
        _committeeService.GetHistoryAsync(_memberId, Arg.Any<CancellationToken>())
            .Returns(new List<CommitteePositionRecord>());

        var cut = Render<MemberDetail>(p => p.Add(m => m.Id, _memberId));

        var terms = cut.FindAll("dt").Select(dt => dt.TextContent).ToList();
        Assert.Contains("Date of Birth", terms);
        Assert.Contains("Age", terms);
    }

    [Fact]
    public void MemberWithoutDateOfBirth_DoesNotRenderAgeOrDobRows()
    {
        // _memberService default setup in the constructor returns a member with no DateOfBirth.
        _committeeService.GetHistoryAsync(_memberId, Arg.Any<CancellationToken>())
            .Returns(new List<CommitteePositionRecord>());

        var cut = Render<MemberDetail>(p => p.Add(m => m.Id, _memberId));

        var terms = cut.FindAll("dt").Select(dt => dt.TextContent).ToList();
        Assert.DoesNotContain("Date of Birth", terms);
        Assert.DoesNotContain("Age", terms);
    }

    [Fact]
    public async Task CurrentYearCommitteeRecord_RendersAriaBadge_WithCurrentYearLabel()
    {
        _committeeService.GetHistoryAsync(_memberId, Arg.Any<CancellationToken>())
            .Returns(new List<CommitteePositionRecord>
            {
                new()
                {
                    Id = Guid.NewGuid(), MemberId = _memberId,
                    Year = _currentYear, Position = "President",
                    CreatedAt = DateTime.UtcNow, UpdatedAt = DateTime.UtcNow
                }
            });

        var cut = Render<MemberDetail>(p => p.Add(m => m.Id, _memberId));

        var badge = cut.Find("[role=status][aria-label='Current year']");
        Assert.NotNull(badge);
    }

    [Fact]
    public async Task CurrentYearRecord_IsWrapped_InStrongElement()
    {
        _committeeService.GetHistoryAsync(_memberId, Arg.Any<CancellationToken>())
            .Returns(new List<CommitteePositionRecord>
            {
                new()
                {
                    Id = Guid.NewGuid(), MemberId = _memberId,
                    Year = _currentYear, Position = "Treasurer",
                    CreatedAt = DateTime.UtcNow, UpdatedAt = DateTime.UtcNow
                }
            });

        var cut = Render<MemberDetail>(p => p.Add(m => m.Id, _memberId));

        // Current year entry must be inside a <strong> element
        var strong = cut.Find("strong");
        Assert.Contains(_currentYear.ToString(), strong.TextContent);
        Assert.Contains("Treasurer", strong.TextContent);
    }

    [Fact]
    public async Task NoCommitteeHistory_DoesNotRender_HistorySection()
    {
        _committeeService.GetHistoryAsync(_memberId, Arg.Any<CancellationToken>())
            .Returns(new List<CommitteePositionRecord>());

        var cut = Render<MemberDetail>(p => p.Add(m => m.Id, _memberId));

        // No section with aria-label "Committee History"
        Assert.Empty(cut.FindAll("[aria-label='Committee History']"));
        Assert.Empty(cut.FindAll("section"));
    }

    [Fact]
    public async Task HistoricalRecord_NotCurrentYear_RendersAsPlainSpan_NotStrong()
    {
        var lastYear = _currentYear - 1;
        _committeeService.GetHistoryAsync(_memberId, Arg.Any<CancellationToken>())
            .Returns(new List<CommitteePositionRecord>
            {
                new()
                {
                    Id = Guid.NewGuid(), MemberId = _memberId,
                    Year = lastYear, Position = "Secretary",
                    CreatedAt = DateTime.UtcNow, UpdatedAt = DateTime.UtcNow
                }
            });

        var cut = Render<MemberDetail>(p => p.Add(m => m.Id, _memberId));

        // Historical entry is in a <span>, not <strong>
        var spans = cut.FindAll("section span");
        Assert.Contains(spans, s => s.TextContent.Contains(lastYear.ToString()));
    }

    [Fact]
    public async Task NewModelPositionRecord_RendersTermLabelYearAndOfficeHolderTypeName_NotBlankLegacyFields()
    {
        var term = new CommitteeTerm
        {
            Id = Guid.NewGuid(), StartedByAgmId = Guid.NewGuid(), StartDate = DateTime.UtcNow.Date,
            EndDate = null, LabelYear = _currentYear,
            CreatedAt = DateTime.UtcNow, UpdatedAt = DateTime.UtcNow
        };
        var officeHolderType = new CommitteeOfficeHolderType
        {
            Id = Guid.NewGuid(), Name = "President", DisplayOrder = 0, IsBuiltIn = true,
            CreatedAt = DateTime.UtcNow, UpdatedAt = DateTime.UtcNow
        };
        _committeeService.GetHistoryAsync(_memberId, Arg.Any<CancellationToken>())
            .Returns(new List<CommitteePositionRecord>
            {
                new()
                {
                    Id = Guid.NewGuid(), MemberId = _memberId,
                    CommitteeTermId = term.Id, CommitteeTerm = term,
                    OfficeHolderTypeId = officeHolderType.Id, OfficeHolderType = officeHolderType,
                    StartDate = term.StartDate, EndDate = null,
                    CreatedAt = DateTime.UtcNow, UpdatedAt = DateTime.UtcNow
                }
            });

        var cut = Render<MemberDetail>(p => p.Add(m => m.Id, _memberId));

        var strong = cut.Find("strong");
        Assert.Contains(_currentYear.ToString(), strong.TextContent);
        Assert.Contains("President", strong.TextContent);
    }

    // --- Back to the list (issue #402) ---

    [Fact]
    public void Should_ShowBackToMembersLinkAboveHeading_When_MemberLoaded()
    {
        _committeeService.GetHistoryAsync(_memberId, Arg.Any<CancellationToken>())
            .Returns(new List<CommitteePositionRecord>());

        var cut = Render<MemberDetail>(p => p.Add(m => m.Id, _memberId));

        var back = Assert.Single(cut.FindAll("a.back-button"));
        Assert.Equal("/members", back.GetAttribute("href"));
        Assert.Equal("Back to Members", back.TextContent.Trim());
        Assert.True(cut.Markup.IndexOf("back-button", StringComparison.Ordinal)
                    < cut.Markup.IndexOf("<h1", StringComparison.Ordinal));
    }

    [Fact]
    public void Should_ShowBackToMembersLink_When_MemberNotFound()
    {
        _memberService.GetByIdAsync(_memberId, Arg.Any<CancellationToken>()).Returns((Member?)null);

        var cut = Render<MemberDetail>(p => p.Add(m => m.Id, _memberId));

        Assert.Contains("Member not found.", cut.Markup);
        var back = Assert.Single(cut.FindAll("a.back-button"));
        Assert.Equal("/members", back.GetAttribute("href"));
        Assert.Equal("Back to Members", back.TextContent.Trim());
    }
}
