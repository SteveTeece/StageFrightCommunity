using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.AspNetCore.Components.Web;
using NSubstitute;
using StageFright.Core.Contracts;
using StageFright.Core.Entities;
using StageFright.Core.Enums;
using StageFright.Core.Exceptions;
using StageFright.Core.Modules.Rehearsals;
using StageFright.UI.Pages.Rehearsals;
using SettingsEntity = StageFright.Core.Entities.Settings;

namespace StageFright.UI.Tests.Pages.Rehearsals;

/// <summary>
/// bUnit tests for AttendanceGrid — member rendering, default checkbox state, save behavior, post-save lock.
/// </summary>
public class AttendanceGridTests : LocalizedTestContext
{
    private readonly IRehearsalService _rehearsalService = Substitute.For<IRehearsalService>();
    private readonly IAttendanceService _attendanceService = Substitute.For<IAttendanceService>();
    private readonly IMemberService _memberService = Substitute.For<IMemberService>();
    private readonly ISettingsService _settingsService = Substitute.For<ISettingsService>();

    private static readonly Guid RehearsalId = new("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");

    private static readonly Rehearsal OpenRehearsal = new()
    {
        Id = RehearsalId,
        Date = new DateTime(2026, 6, 1, 0, 0, 0, DateTimeKind.Utc),
        Time = TimeSpan.FromHours(19),
        StoredAttendanceRate = null, // not yet recorded
        CreatedAt = DateTime.UtcNow, UpdatedAt = DateTime.UtcNow
    };

    private static readonly Rehearsal LockedRehearsal = new()
    {
        Id = RehearsalId,
        Date = new DateTime(2026, 6, 1, 0, 0, 0, DateTimeKind.Utc),
        Time = TimeSpan.FromHours(19),
        StoredAttendanceRate = 80m, // already recorded
        CreatedAt = DateTime.UtcNow, UpdatedAt = DateTime.UtcNow
    };

    private static readonly Rehearsal FutureRehearsal = new()
    {
        Id = RehearsalId,
        Date = DateTime.Today.AddDays(1),
        Time = TimeSpan.FromHours(19),
        StoredAttendanceRate = null,
        CreatedAt = DateTime.UtcNow, UpdatedAt = DateTime.UtcNow
    };

    public AttendanceGridTests()
    {
        Services.AddSingleton(_rehearsalService);
        Services.AddSingleton(_attendanceService);
        Services.AddSingleton(_memberService);
        Services.AddSingleton(_settingsService);

        // Default: open rehearsal (not yet recorded)
        _rehearsalService.GetAllAsync(Arg.Any<CancellationToken>())
            .Returns(new List<Rehearsal> { OpenRehearsal });

        _settingsService.GetAsync(Arg.Any<CancellationToken>())
            .Returns(new SettingsEntity
            {
                Id = Guid.NewGuid(), OrganizationName = "Test",
                AnnualFee = 50m, AttendanceFee = 10m,
                MembershipRenewalMonth = 1, MaxAgeRangeYears = 150,
                MinimumMemberAge = 0, SchemaVersion = "1.0.0",
                CreatedAt = DateTime.UtcNow, UpdatedAt = DateTime.UtcNow
            });

        _memberService.GetByStatusAsync(MemberStatus.Active, Arg.Any<CancellationToken>())
            .Returns(new List<Member>
            {
                ActiveMember("Alice"),
                ActiveMember("Bob")
            });

        _memberService.GetByStatusAsync(MemberStatus.Inactive, Arg.Any<CancellationToken>())
            .Returns(new List<Member>());

        // Default: no paid-status data unless a test overrides it (only consulted once a
        // rehearsal's attendance is already recorded).
        _attendanceService.GetPaidStatusByRehearsalAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns(new Dictionary<Guid, bool>());

        _attendanceService.GetFeeAmountAsync(Arg.Any<CancellationToken>()).Returns(10m);
        _attendanceService.GetDifferenceAccountsAsync(Arg.Any<CancellationToken>())
            .Returns(new List<Account>
            {
                new() { Id = IncomeAccountId, Name = "Attendance Income", Type = AccountType.Income, AccountNumber = "4000" },
                new() { Id = ExpenseAccountId, Name = "Sundry Expenses", Type = AccountType.Expense, AccountNumber = "6100" }
            });
    }

    private static readonly Guid IncomeAccountId = new("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb");
    private static readonly Guid ExpenseAccountId = new("cccccccc-cccc-cccc-cccc-cccccccccccc");

    [Fact]
    public void Renders_AllActiveMembers_InGrid()
    {
        var cut = RenderWithId();

        var rows = cut.FindAll("tbody tr");
        Assert.Equal(2, rows.Count);
        Assert.Contains("Alice", cut.Markup);
        Assert.Contains("Bob", cut.Markup);
    }

    [Fact]
    public void Default_MarkAsUnpaid_IsUnchecked()
    {
        var cut = RenderWithId();

        // All "Mark as unpaid" checkboxes should be unchecked by default
        var unpaidChecks = cut.FindAll("input[type=checkbox][id^='unpaid-']");
        Assert.All(unpaidChecks, cb => Assert.False(cb.HasAttribute("checked")));
    }

    [Fact]
    public void Default_Attended_IsUnchecked()
    {
        var cut = RenderWithId();

        var attendedChecks = cut.FindAll("input[type=checkbox][id^='attended-']");
        Assert.All(attendedChecks, cb => Assert.False(cb.HasAttribute("checked")));
    }

    // --- Select All ---

    [Fact]
    public void Renders_SelectAllCheckbox_BelowAttendedColumnTitle_InParentheses()
    {
        var cut = RenderWithId();

        var header = cut.Find("thead th:first-child");
        Assert.NotNull(header.QuerySelector("#select-all-attended"));
        Assert.Contains("Select All", header.TextContent);
        Assert.Contains("Attended", header.TextContent);
        Assert.True(
            header.TextContent.IndexOf("Attended", StringComparison.Ordinal) <
            header.TextContent.IndexOf("Select All", StringComparison.Ordinal),
            "Attended should appear before the Select All control in the header's text content.");

        var inline = header.QuerySelector(".select-all-inline");
        Assert.NotNull(inline);
        Assert.StartsWith("(", inline!.TextContent.TrimStart());
        Assert.EndsWith(")", inline.TextContent.TrimEnd());
    }

    [Fact]
    public void CheckingSelectAll_ChecksAllRowCheckboxes()
    {
        var cut = RenderWithId();

        cut.Find("#select-all-attended").Change(true);

        var checkboxes = cut.FindAll("input[type=checkbox][id^='attended-']");
        Assert.All(checkboxes, cb => Assert.True(cb.HasAttribute("checked")));
    }

    [Fact]
    public void UncheckingSelectAll_ClearsAllRowCheckboxes()
    {
        var cut = RenderWithId();
        cut.Find("#select-all-attended").Change(true);

        cut.Find("#select-all-attended").Change(false);

        var checkboxes = cut.FindAll("input[type=checkbox][id^='attended-']");
        Assert.All(checkboxes, cb => Assert.False(cb.HasAttribute("checked")));
    }

    [Fact]
    public async Task ClickSave_AfterSelectAll_SendsAllMembersAsAttended()
    {
        var cut = RenderWithId();
        cut.Find("#select-all-attended").Change(true);

        await cut.Find("#save-attendance").ClickAsync(new MouseEventArgs());
        await cut.Find("#cash-received-confirm").ClickAsync(new MouseEventArgs());

        await _attendanceService.Received(1).RecordBatchAsync(
            RehearsalId,
            Arg.Is<IReadOnlyList<AttendanceBatchItem>>(items =>
                items!.Count == 2 && items.All(i => i.Attended)),
            Arg.Any<AttendanceCashReceipt>(),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public void SaveButton_Renders()
    {
        var cut = RenderWithId();

        cut.Find("button.btn-primary");
    }

    [Fact]
    public async Task ClickSave_CallsAttendanceService_RecordBatchAsync()
    {
        var cut = RenderWithId();

        await cut.Find("button.btn-primary").ClickAsync(new MouseEventArgs());

        // Nobody ticked as paid: saves straight away with no cash received (issue #404).
        await _attendanceService.Received(1).RecordBatchAsync(
            RehearsalId,
            Arg.Any<IReadOnlyList<AttendanceBatchItem>>(),
            Arg.Is<AttendanceCashReceipt>(r => r!.AmountReceived == 0m && r.DifferenceAccountId == null),
            Arg.Any<CancellationToken>());
        Assert.Empty(cut.FindAll("#cash-received-dialog"));
    }

    [Fact]
    public void WhenAttendanceAlreadyRecorded_PaidCheckbox_ReflectsActualPaidStatus_NotAttended()
    {
        // Regression for #281: the read-only "Paid" checkbox must not just mirror "Attended".
        var member = ActiveMember("Carol");
        var record = new AttendanceRecord
        {
            Id = Guid.NewGuid(), RehearsalId = RehearsalId, MemberId = member.Id,
            Attended = true, Member = member, CreatedAt = DateTime.UtcNow
        };
        _rehearsalService.GetAllAsync(Arg.Any<CancellationToken>())
            .Returns(new List<Rehearsal> { LockedRehearsal });
        _attendanceService.GetByRehearsalAsync(RehearsalId, Arg.Any<CancellationToken>())
            .Returns(new List<AttendanceRecord> { record });
        // Attended but the fee was marked unpaid at recording time — Paid must show unchecked.
        _attendanceService.GetPaidStatusByRehearsalAsync(RehearsalId, Arg.Any<CancellationToken>())
            .Returns(new Dictionary<Guid, bool> { [member.Id] = false });

        var cut = RenderWithId();

        var paidCheckbox = cut.Find($"input[aria-label='{member.SortableFullName} paid']");
        Assert.False(paidCheckbox.HasAttribute("checked"));
    }

    [Fact]
    public void WhenAttendanceAlreadyRecorded_ShowsLockedMessage_AndNoSaveButton()
    {
        _rehearsalService.GetAllAsync(Arg.Any<CancellationToken>())
            .Returns(new List<Rehearsal> { LockedRehearsal });

        var cut = RenderWithId();

        Assert.Contains("immutable", cut.Markup, StringComparison.OrdinalIgnoreCase);
        Assert.Empty(cut.FindAll("button.btn-primary"));
    }

    [Fact]
    public void WhenRehearsalDateInFuture_ShowsNotYetMessage_AndNoSaveButton()
    {
        _rehearsalService.GetAllAsync(Arg.Any<CancellationToken>())
            .Returns(new List<Rehearsal> { FutureRehearsal });

        var cut = RenderWithId();

        Assert.Contains("Attendance can be recorded starting", cut.Markup);
        Assert.Empty(cut.FindAll("button.btn-primary"));
    }

    // --- Helpers ---

    private IRenderedComponent<AttendanceGrid> RenderWithId() =>
        Render<AttendanceGrid>(p => p.Add(x => x.RehearsalId, RehearsalId));

    private static Member ActiveMember(string name) => new()
    {
        Id = Guid.NewGuid(), FirstName = name, StreetAddress = "1 St",
        Status = MemberStatus.Active, ActivateDate = DateTime.UtcNow.Date,
        JoinDate = DateTime.UtcNow, CreatedAt = DateTime.UtcNow, UpdatedAt = DateTime.UtcNow
    };

    // --- Back to the list (issue #402) ---

    [Fact]
    public void Should_ShowBackLink_When_RehearsalAlreadyRecorded()
    {
        _rehearsalService.GetAllAsync(Arg.Any<CancellationToken>())
            .Returns(new List<Rehearsal> { LockedRehearsal });

        var cut = RenderWithId();

        var back = Assert.Single(cut.FindAll("a.back-button"));
        Assert.Equal("/rehearsals", back.GetAttribute("href"));
        Assert.Equal("Back to Rehearsals", back.TextContent.Trim());
    }

    [Fact]
    public void Should_ShowBackLink_When_RehearsalDateInFuture()
    {
        _rehearsalService.GetAllAsync(Arg.Any<CancellationToken>())
            .Returns(new List<Rehearsal> { FutureRehearsal });

        var cut = RenderWithId();

        var back = Assert.Single(cut.FindAll("a.back-button"));
        Assert.Equal("/rehearsals", back.GetAttribute("href"));
        Assert.Equal("Back to Rehearsals", back.TextContent.Trim());
    }

    [Fact]
    public void Should_ShowBackLink_When_RehearsalNotFound()
    {
        _rehearsalService.GetAllAsync(Arg.Any<CancellationToken>())
            .Returns(new List<Rehearsal> {});

        var cut = RenderWithId();

        var back = Assert.Single(cut.FindAll("a.back-button"));
        Assert.Equal("/rehearsals", back.GetAttribute("href"));
        Assert.Equal("Back to Rehearsals", back.TextContent.Trim());
    }

    [Fact]
    public void Should_HideBackLink_When_InEntryMode()
    {
        var cut = RenderWithId();

        Assert.Empty(cut.FindAll("a.back-button"));
    }

    // --- Cash received confirmation (issue #404) ---

    private async Task<IRenderedComponent<AttendanceGrid>> OpenCashReceivedDialogAsync()
    {
        var cut = RenderWithId();
        cut.Find("#select-all-attended").Change(true);
        await cut.Find("#save-attendance").ClickAsync(new MouseEventArgs());
        return cut;
    }

    [Fact]
    public void Should_ShowRunningTotalOfPaidFees_When_MembersMarkedPresent()
    {
        var cut = RenderWithId();
        Assert.Equal("Fees collected: $0.00", cut.Find("#fees-collected-total").TextContent);

        cut.Find("#select-all-attended").Change(true);
        Assert.Equal("Fees collected: $20.00", cut.Find("#fees-collected-total").TextContent);

        cut.FindAll("input[id^='paid-']")[0].Change(false);
        Assert.Equal("Fees collected: $10.00", cut.Find("#fees-collected-total").TextContent);
    }

    [Fact]
    public void Should_TickPaid_When_MemberMarkedPresent()
    {
        var cut = RenderWithId();

        cut.FindAll("input[id^='attended-']")[0].Change(true);

        Assert.True(cut.FindAll("input[id^='paid-']")[0].HasAttribute("checked"));
    }

    [Fact]
    public async Task Should_OpenDialogPrefilledWithFeesDue_When_SavingWithPaidFees()
    {
        var cut = await OpenCashReceivedDialogAsync();

        cut.Find("#cash-received-dialog");
        Assert.Equal(20m, decimal.Parse(cut.Find("#amount-received").GetAttribute("value")!, System.Globalization.CultureInfo.InvariantCulture));
        Assert.Contains("$20.00", cut.Find("#cash-received-dialog .modal-body p").TextContent);
        await _attendanceService.DidNotReceive().RecordBatchAsync(
            Arg.Any<Guid>(), Arg.Any<IReadOnlyList<AttendanceBatchItem>>(), Arg.Any<AttendanceCashReceipt>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Should_SaveTheConfirmedAmount_When_AmountMatchesFeesDue()
    {
        var cut = await OpenCashReceivedDialogAsync();

        await cut.Find("#cash-received-confirm").ClickAsync(new MouseEventArgs());

        await _attendanceService.Received(1).RecordBatchAsync(
            RehearsalId, Arg.Any<IReadOnlyList<AttendanceBatchItem>>(),
            Arg.Is<AttendanceCashReceipt>(r => r!.AmountReceived == 20m && r.DifferenceAccountId == null),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Should_OfferToCheckTicksOrAccept_When_AmountDiffersFromFeesDue()
    {
        var cut = await OpenCashReceivedDialogAsync();

        cut.Find("#amount-received").Input("15");
        await cut.Find("#cash-received-confirm").ClickAsync(new MouseEventArgs());

        Assert.Equal("The cash received is $5.00 less than the fees ticked as paid.", cut.Find("#cash-difference").TextContent);
        cut.Find("#check-paid-ticks");
        cut.Find("#accept-amount");
        await _attendanceService.DidNotReceive().RecordBatchAsync(
            Arg.Any<Guid>(), Arg.Any<IReadOnlyList<AttendanceBatchItem>>(), Arg.Any<AttendanceCashReceipt>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Should_ShowOverageMessage_When_MoreCashReceivedThanFeesDue()
    {
        var cut = await OpenCashReceivedDialogAsync();

        cut.Find("#amount-received").Input("22.5");
        await cut.Find("#cash-received-confirm").ClickAsync(new MouseEventArgs());

        Assert.Equal("The cash received is $2.50 more than the fees ticked as paid.", cut.Find("#cash-difference").TextContent);
    }

    [Fact]
    public async Task Should_CloseDialogWithoutSaving_When_CheckPaidTicksChosen()
    {
        var cut = await OpenCashReceivedDialogAsync();
        cut.Find("#amount-received").Input("15");
        await cut.Find("#cash-received-confirm").ClickAsync(new MouseEventArgs());

        await cut.Find("#check-paid-ticks").ClickAsync(new MouseEventArgs());

        Assert.Empty(cut.FindAll("#cash-received-dialog"));
        await _attendanceService.DidNotReceive().RecordBatchAsync(
            Arg.Any<Guid>(), Arg.Any<IReadOnlyList<AttendanceBatchItem>>(), Arg.Any<AttendanceCashReceipt>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Should_CloseDialogWithoutSaving_When_CancelChosen()
    {
        var cut = await OpenCashReceivedDialogAsync();

        await cut.Find("#cash-received-cancel").ClickAsync(new MouseEventArgs());

        Assert.Empty(cut.FindAll("#cash-received-dialog"));
    }

    [Fact]
    public async Task Should_AskForTheDifferenceAccount_When_ActualAmountAccepted()
    {
        var cut = await OpenCashReceivedDialogAsync();
        cut.Find("#amount-received").Input("15");
        await cut.Find("#cash-received-confirm").ClickAsync(new MouseEventArgs());

        await cut.Find("#accept-amount").ClickAsync(new MouseEventArgs());

        var options = cut.FindAll("#difference-account option");
        Assert.Equal(["Choose an account", "4000 Attendance Income", "6100 Sundry Expenses"],
            options.Select(o => o.TextContent.Trim()));
        Assert.True(cut.Find("#save-with-difference").HasAttribute("disabled"));
    }

    [Fact]
    public async Task Should_SaveTheActualAmountWithTheChosenAccount_When_DifferenceAccountSelected()
    {
        var cut = await OpenCashReceivedDialogAsync();
        cut.Find("#amount-received").Input("15");
        await cut.Find("#cash-received-confirm").ClickAsync(new MouseEventArgs());
        await cut.Find("#accept-amount").ClickAsync(new MouseEventArgs());

        cut.Find("#difference-account").Change(ExpenseAccountId.ToString());
        await cut.Find("#save-with-difference").ClickAsync(new MouseEventArgs());

        await _attendanceService.Received(1).RecordBatchAsync(
            RehearsalId, Arg.Any<IReadOnlyList<AttendanceBatchItem>>(),
            Arg.Is<AttendanceCashReceipt>(r => r!.AmountReceived == 15m && r.DifferenceAccountId == ExpenseAccountId),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Should_ShowAmountError_When_AmountReceivedLeftBlank()
    {
        var cut = await OpenCashReceivedDialogAsync();

        cut.Find("#amount-received").Input("");
        await cut.Find("#cash-received-confirm").ClickAsync(new MouseEventArgs());

        Assert.Equal("Enter an amount of zero or more.", cut.Find("#amount-received-error").TextContent);
        await _attendanceService.DidNotReceive().RecordBatchAsync(
            Arg.Any<Guid>(), Arg.Any<IReadOnlyList<AttendanceBatchItem>>(), Arg.Any<AttendanceCashReceipt>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Should_ShowAmountError_When_AmountReceivedNegative()
    {
        var cut = await OpenCashReceivedDialogAsync();

        cut.Find("#amount-received").Input("-3");
        await cut.Find("#cash-received-confirm").ClickAsync(new MouseEventArgs());

        cut.Find("#amount-received-error");
    }

    [Fact]
    public async Task Should_CloseDialogAndShowError_When_ServiceRejectsTheReceipt()
    {
        _attendanceService.RecordBatchAsync(
                Arg.Any<Guid>(), Arg.Any<IReadOnlyList<AttendanceBatchItem>>(), Arg.Any<AttendanceCashReceipt>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromException(new ValidationException("Rejected", "Test", "Test")));
        var cut = await OpenCashReceivedDialogAsync();

        await cut.Find("#cash-received-confirm").ClickAsync(new MouseEventArgs());

        Assert.Empty(cut.FindAll("#cash-received-dialog"));
        Assert.Equal("Rejected", cut.Find(".alert-danger").TextContent);
    }

    [Fact]
    public async Task Should_CloseDialogAndShowGenericError_When_SaveFailsUnexpectedly()
    {
        _attendanceService.RecordBatchAsync(
                Arg.Any<Guid>(), Arg.Any<IReadOnlyList<AttendanceBatchItem>>(), Arg.Any<AttendanceCashReceipt>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromException(new InvalidOperationException("boom")));
        var cut = await OpenCashReceivedDialogAsync();

        await cut.Find("#cash-received-confirm").ClickAsync(new MouseEventArgs());

        Assert.Empty(cut.FindAll("#cash-received-dialog"));
        cut.Find(".alert-danger");
    }
}
