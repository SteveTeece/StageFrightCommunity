using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.Localization;
using StageFright.Core.Contracts;
using StageFright.Core.Entities;
using StageFright.Core.Enums;
using StageFright.Core.Exceptions;
using StageFright.Core.Localization;
using StageFright.Core.Modules.Rehearsals;
using StageFright.UI.Resources.Strings;

namespace StageFright.UI.Pages.Rehearsals;

public partial class AttendanceGrid
{
    [Parameter] public Guid RehearsalId { get; set; }

    [Inject] private IRehearsalService RehearsalService { get; set; } = null!;
    [Inject] private IAttendanceService AttendanceService { get; set; } = null!;
    [Inject] private IMemberService MemberService { get; set; } = null!;
    [Inject] private NavigationManager Nav { get; set; } = null!;
    [Inject] private IStringLocalizer<RehearsalsResource> L { get; set; } = null!;
    [Inject] private IStringLocalizer<SharedResource> Shared { get; set; } = null!;
    [Inject] private ILocalizer Loc { get; set; } = null!;

    private bool _loading = true;
    private bool _saving;
    private bool _alreadyRecorded;
    private bool _isFutureDate;
    private string? _errorMessage;
    private Rehearsal? _rehearsal;
    private List<Member> _members = new();
    private List<AttendanceRow> _rows = new();
    private List<AttendanceRecord> _recordedAttendance = new();
    private IReadOnlyDictionary<Guid, bool> _paidByMemberId = new Dictionary<Guid, bool>();
    private decimal _attendanceFee;

    // Issue #404: the cash-received dialog shown on Save while any fee is ticked as paid.
    private bool _showReceiptDialog;
    private ReceiptStep _receiptStep;
    private decimal? _amountReceived;
    private string? _amountError;
    private string _differenceAccountId = string.Empty;
    private List<Account> _differenceAccounts = new();

    protected override async Task OnInitializedAsync()
    {
        try
        {
            var all = await RehearsalService.GetAllAsync();
            _rehearsal = all.FirstOrDefault(r => r.Id == RehearsalId);

            if (_rehearsal is null)
            {
                _errorMessage = L["Rehearsals_Attendance_NotFound"];
                return;
            }

            if (_rehearsal.StoredAttendanceRate.HasValue)
            {
                _alreadyRecorded = true;
                _recordedAttendance = (await AttendanceService.GetByRehearsalAsync(RehearsalId)).ToList();
                _paidByMemberId = await AttendanceService.GetPaidStatusByRehearsalAsync(RehearsalId);
                return;
            }

            if (_rehearsal.Date.Date > DateTime.Today)
            {
                _isFutureDate = true;
                return;
            }

            // The gross fee each attended member is charged, so the running total matches
            // exactly what the cash receipt will clear (tax included under Exclusive mode).
            _attendanceFee = await AttendanceService.GetFeeAmountAsync();
            _differenceAccounts = (await AttendanceService.GetDifferenceAccountsAsync()).ToList();

            _members = (await MemberService.GetByStatusAsync(MemberStatus.Active))
                .OrderBy(m => m.LastName).ThenBy(m => m.FirstName)
                .ToList();

            _rows = _members.Select(m => new AttendanceRow
            {
                MemberId = m.Id,
                MemberName = m.SortableFullName,
                MemberIsActive = m.Status == MemberStatus.Active,
                Attended = false,
                Paid = false
            }).ToList();
        }
        catch (Exception)
        {
            _errorMessage = Shared["Shared_Error_Unexpected"];
        }
        finally
        {
            _loading = false;
        }
    }

    // Issue #402: the shared Back button shows only while this screen is read-only (rehearsal
    // not found, already recorded, or future-dated); in entry mode the form's own Cancel is
    // the way out, as on every other add/edit screen.
    private bool ShowBackButton => !_loading && (_rehearsal is null || _alreadyRecorded || _isFutureDate);

    private bool AllAttended => _rows.Count > 0 && _rows.All(r => r.Attended);

    private void ToggleSelectAll(bool value)
    {
        foreach (var row in _rows)
            row.Attended = value;
    }

    /// <summary>The running total of the fees ticked as paid (issue #404).</summary>
    private decimal FeesDue => _rows.Count(r => r.Attended && r.Paid) * _attendanceFee;

    /// <summary>Cash received less the fees due: negative is a shortfall, positive an overage.</summary>
    private decimal Difference => (_amountReceived ?? 0m) - FeesDue;

    /// <summary>
    /// Save: while any fee is ticked as paid, first asks the user to confirm or correct the cash
    /// received; otherwise saves straight away with no cash received.
    /// </summary>
    private async Task SaveAttendance()
    {
        _errorMessage = null;

        if (FeesDue == 0m)
        {
            await SaveAsync(new AttendanceCashReceipt { AmountReceived = 0m });
            return;
        }

        _amountReceived = FeesDue;
        _amountError = null;
        _differenceAccountId = string.Empty;
        _receiptStep = ReceiptStep.Amount;
        _showReceiptDialog = true;
    }

    /// <summary>Confirms the amount: saves when it matches the fees due, otherwise shows the difference.</summary>
    private async Task ConfirmAmount()
    {
        if (_amountReceived is not >= 0m)
        {
            _amountError = L["Rehearsals_Attendance_AmountReceivedInvalid"];
            return;
        }

        _amountError = null;

        if (Difference == 0m)
        {
            await SaveAsync(new AttendanceCashReceipt { AmountReceived = _amountReceived.Value });
            return;
        }

        _receiptStep = ReceiptStep.Difference;
    }

    /// <summary>Closes the dialog so the user can correct the Paid ticks.</summary>
    private void CheckPaidTicks() => _showReceiptDialog = false;

    /// <summary>Accepts the amount actually received; the user then chooses where the difference goes.</summary>
    private void AcceptAmount() => _receiptStep = ReceiptStep.Account;

    private bool HasDifferenceAccount => Guid.TryParse(_differenceAccountId, out _);

    /// <summary>Saves the accepted amount with the difference posted to the chosen account.</summary>
    private async Task SaveWithDifference()
    {
        if (!Guid.TryParse(_differenceAccountId, out var accountId))
            return;

        await SaveAsync(new AttendanceCashReceipt
        {
            AmountReceived = _amountReceived ?? 0m,
            DifferenceAccountId = accountId
        });
    }

    private async Task SaveAsync(AttendanceCashReceipt receipt)
    {
        _saving = true;
        _errorMessage = null;

        try
        {
            var items = _rows.Select(r => new AttendanceBatchItem
            {
                MemberId = r.MemberId,
                Attended = r.Attended,
                MarkAsUnpaid = !r.Paid
            }).ToList();

            await AttendanceService.RecordBatchAsync(RehearsalId, items, receipt);
            Nav.NavigateTo("/rehearsals");
        }
        catch (ValidationException ex)
        {
            _showReceiptDialog = false;
            _errorMessage = ex.Message;
        }
        catch (Exception)
        {
            _showReceiptDialog = false;
            _errorMessage = Shared["Shared_Error_Unexpected"];
        }
        finally
        {
            _saving = false;
        }
    }

    /// <summary>Running total shown under the grid.</summary>
    private string RunningTotalText() =>
        Loc.Get<RehearsalsResource>("Rehearsals_Attendance_RunningTotal", MoneyFormatter.Format(FeesDue));

    /// <summary>The dialog's opening prompt, quoting the fees due.</summary>
    private string ConfirmBodyText() =>
        Loc.Get<RehearsalsResource>("Rehearsals_Attendance_ConfirmBody", MoneyFormatter.Format(FeesDue));

    /// <summary>The shortfall or overage message.</summary>
    private string DifferenceText() =>
        Loc.Get<RehearsalsResource>(
            Difference < 0m ? "Rehearsals_Attendance_ShortfallMessage" : "Rehearsals_Attendance_OverageMessage",
            MoneyFormatter.Format(Math.Abs(Difference)));

    /// <summary>Browser tab title — depends on whether attendance is already recorded.</summary>
    private string PageTitleText() =>
        _alreadyRecorded ? L["Rehearsals_Attendance_PageTitleView"] : L["Rehearsals_Attendance_PageTitleRecord"];

    /// <summary>Page heading — depends on whether attendance is already recorded.</summary>
    private string HeadingText() =>
        _alreadyRecorded ? L["Rehearsals_Attendance_HeadingView"] : L["Rehearsals_Attendance_HeadingRecord"];

    /// <summary>Info banner shown when attendance has already been recorded, with the stored rate.</summary>
    private string RecordedBannerText() =>
        Loc.Get<RehearsalsResource>("Rehearsals_Attendance_RecordedBanner", _rehearsal?.StoredAttendanceRate?.ToString("F1") ?? string.Empty);

    /// <summary>Notice shown when the rehearsal date is still in the future.</summary>
    private string FutureNoticeText() =>
        Loc.Get<RehearsalsResource>("Rehearsals_Attendance_FutureNotice", _rehearsal?.Date.ToString("dddd, d MMMM yyyy") ?? string.Empty);

    /// <summary>aria-label for a row's Attended checkbox.</summary>
    private string AttendedAriaLabel(string memberName) =>
        Loc.Get<RehearsalsResource>("Rehearsals_Attendance_AttendedAriaLabel", memberName);

    /// <summary>aria-label for a row's Paid checkbox in the read-only recorded view.</summary>
    private string PaidAriaLabel(string memberName) =>
        Loc.Get<RehearsalsResource>("Rehearsals_Attendance_PaidAriaLabel", memberName);

    /// <summary>aria-label for a row's Paid checkbox while recording.</summary>
    private string MarkPaidAriaLabel(string memberName) =>
        Loc.Get<RehearsalsResource>("Rehearsals_Attendance_MarkPaidAriaLabel", memberName);

    /// <summary>The cash-received dialog's steps (issue #404).</summary>
    private enum ReceiptStep
    {
        /// <summary>Confirm or edit the amount received.</summary>
        Amount,

        /// <summary>The amount differs: check the Paid ticks or accept it.</summary>
        Difference,

        /// <summary>Accepted: choose the account for the difference.</summary>
        Account
    }

    private sealed class AttendanceRow
    {
        public Guid MemberId { get; init; }
        public string MemberName { get; init; } = string.Empty;
        public bool MemberIsActive { get; init; }
        private bool _attended;
        private bool _paid;

        public bool Attended
        {
            get => _attended;
            set
            {
                _attended = value;
                if (value)
                    _paid = true;
                else
                    _paid = false;
            }
        }

        public bool Paid
        {
            get => _paid;
            set => _paid = value;
        }
    }
}
