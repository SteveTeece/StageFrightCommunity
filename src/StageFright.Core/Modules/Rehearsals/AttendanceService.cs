using StageFright.Core.Contracts;
using StageFright.Core.Entities;
using StageFright.Core.Enums;
using StageFright.Core.Exceptions;
using StageFright.Core.Localization;
using StageFright.Core.Modules.Finance;
using StageFright.Core.Modules.Localization.Resources;

namespace StageFright.Core.Modules.Rehearsals;

/// <summary>
/// Records batch attendance for a rehearsal in a single atomic transaction.
/// GL logic:
///   Accrual, per attended member: Debit MemberReceivable (1200) / Credit first-available Income account.
///   Cash receipt, once per rehearsal (issue #404): one <see cref="JournalEntryType.AttendanceReceipt"/>
///   journal with a single Debit to Petty Cash (1100) for the cash actually received, a Credit to
///   MemberReceivable for each fee paid at creation, and — when the cash differs from the fees
///   due — a line on the income or expense account the user chose for the difference.
/// System account GUIDs are the seeded fixed values from StageFrightDbContext.
/// </summary>
public class AttendanceService : IAttendanceService
{
    private readonly IRehearsalRepository _rehearsalRepo;
    private readonly IAttendanceRepository _attendanceRepo;
    private readonly IMemberRepository _memberRepo;
    private readonly IFeeRepository _feeRepo;
    private readonly IPaymentRepository _paymentRepo;
    private readonly IGLRepository _glRepo;
    private readonly IJournalEntryRepository _journalRepo;
    private readonly IAccountRepository _accountRepo;
    private readonly ISettingsRepository _settingsRepo;
    private readonly IAuditTrailService _audit;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IRehearsalService _rehearsalService;
    private readonly ILocalizer _localizer;

    public AttendanceService(
        IRehearsalRepository rehearsalRepo,
        IAttendanceRepository attendanceRepo,
        IMemberRepository memberRepo,
        IFeeRepository feeRepo,
        IPaymentRepository paymentRepo,
        IGLRepository glRepo,
        IJournalEntryRepository journalRepo,
        IAccountRepository accountRepo,
        ISettingsRepository settingsRepo,
        IAuditTrailService audit,
        IUnitOfWork unitOfWork,
        IRehearsalService rehearsalService,
        ILocalizer localizer)
    {
        _rehearsalRepo = rehearsalRepo;
        _attendanceRepo = attendanceRepo;
        _memberRepo = memberRepo;
        _feeRepo = feeRepo;
        _paymentRepo = paymentRepo;
        _glRepo = glRepo;
        _journalRepo = journalRepo;
        _accountRepo = accountRepo;
        _settingsRepo = settingsRepo;
        _audit = audit;
        _unitOfWork = unitOfWork;
        _rehearsalService = rehearsalService;
        _localizer = localizer;
    }

    public async Task<IReadOnlyList<AttendanceRecord>> GetByRehearsalAsync(Guid rehearsalId, CancellationToken ct = default)
    {
        return await _attendanceRepo.GetByRehearsalAsync(rehearsalId, ct);
    }

    public async Task<IReadOnlyDictionary<Guid, bool>> GetPaidStatusByRehearsalAsync(Guid rehearsalId, CancellationToken ct = default)
    {
        var fees = await _feeRepo.GetByRehearsalAsync(rehearsalId, ct);
        return fees
            .Where(f => f.FeeType == FeeType.Attendance)
            .ToDictionary(f => f.MemberId, f => f.PaidAtCreation);
    }

    public async Task<decimal> GetFeeAmountAsync(CancellationToken ct = default)
    {
        var settings = await _settingsRepo.GetAsync(ct);
        return settings is null ? 0m : SplitFee(settings).Gross;
    }

    public async Task<IReadOnlyList<Account>> GetDifferenceAccountsAsync(CancellationToken ct = default)
    {
        var accounts = await _accountRepo.GetAllAsync(ct);
        return accounts
            .Where(IsDifferenceAccount)
            .OrderBy(a => a.AccountNumber)
            .ToList();
    }

    public Task RecordBatchAsync(Guid rehearsalId, IReadOnlyList<AttendanceBatchItem> items, CancellationToken ct = default) =>
        RecordAsync(rehearsalId, items, receipt: null, ct);

    public Task RecordBatchAsync(Guid rehearsalId, IReadOnlyList<AttendanceBatchItem> items, AttendanceCashReceipt receipt, CancellationToken ct = default) =>
        RecordAsync(rehearsalId, items, receipt, ct);

    /// <summary>
    /// Shared implementation. A null <paramref name="receipt"/> means the cash received equals the fees due.
    /// </summary>
    private async Task RecordAsync(Guid rehearsalId, IReadOnlyList<AttendanceBatchItem> items, AttendanceCashReceipt? receipt, CancellationToken ct)
    {
        var rehearsal = await _rehearsalRepo.GetByIdAsync(rehearsalId, ct)
            ?? throw new EntityNotFoundException("Rehearsal", rehearsalId, nameof(RecordBatchAsync));

        if (rehearsal.Date.Date > DateTime.Today)
            throw new ValidationException(
                _localizer.Get<ValidationResource>("Validation_Attendance_BeforeRehearsalDate"),
                "Rehearsal", nameof(RecordBatchAsync), rehearsalId);

        if (receipt is { AmountReceived: < 0m })
            throw new ValidationException(
                _localizer.Get<ValidationResource>("Validation_Attendance_AmountReceivedNegative"),
                nameof(AttendanceCashReceipt), nameof(RecordBatchAsync), rehearsalId);

        var settings = await _settingsRepo.GetAsync(ct)
            ?? throw new ValidationException(_localizer.Get<ValidationResource>("Validation_Settings_NotConfigured"), "Settings", nameof(RecordBatchAsync));

        // Resolve income account once for the whole batch
        var accounts = await _accountRepo.GetAllAsync(ct);
        var incomeAccount = accounts.FirstOrDefault(c => c.Type == AccountType.Income && !c.IsSystem)
            ?? throw new ValidationException(
                _localizer.Get<ValidationResource>("Validation_Attendance_NoIncomeAccount"),
                "Account", nameof(RecordBatchAsync));

        Account? differenceAccount = null;
        if (receipt?.DifferenceAccountId is { } differenceAccountId)
        {
            differenceAccount = accounts.FirstOrDefault(a => a.Id == differenceAccountId && IsDifferenceAccount(a))
                ?? throw new ValidationException(
                    _localizer.Get<ValidationResource>("Validation_Attendance_DifferenceAccountInvalid"),
                    "Account", nameof(RecordBatchAsync), differenceAccountId);
        }

        // Per-fee-type tax treatment, stamped on each Fee at accrual. Tax is recognised
        // at accrual only — the cash receipt below always clears the gross receivable.
        var (taxCode, grossAmount, incomeAmount, taxAmount) = SplitFee(settings);

        int presentCount = 0;
        var attendanceRecords = new List<AttendanceRecord>();

        await _unitOfWork.ExecuteInTransactionAsync(async innerCt =>
        {
            // Each fee paid at creation, with its Payment, cleared by the one cash receipt below.
            var paidFees = new List<(Guid MemberId, Guid FeeId, Guid PaymentId)>();

            foreach (var item in items)
            {
                // Idempotency: skip if already recorded
                if (await _attendanceRepo.ExistsAsync(rehearsalId, item.MemberId, innerCt))
                    continue;

                var member = await _memberRepo.GetByIdAsync(item.MemberId, innerCt);
                if (member is null)
                    continue;

                attendanceRecords.Add(new AttendanceRecord
                {
                    Id = Guid.NewGuid(),
                    RehearsalId = rehearsalId,
                    MemberId = item.MemberId,
                    Attended = item.Attended,
                    CreatedAt = DateTime.UtcNow
                });

                if (!item.Attended)
                    continue;

                if (member.Status != MemberStatus.Active)
                    continue;

                presentCount++;

                bool paidAtCreation = !item.MarkAsUnpaid;
                var now = DateTime.UtcNow;

                // Create attendance fee
                var fee = new Fee
                {
                    Id = Guid.NewGuid(),
                    MemberId = item.MemberId,
                    FeeType = FeeType.Attendance,
                    Amount = grossAmount,
                    FeeDate = rehearsal.Date,
                    DueDate = rehearsal.Date,
                    PaidAtCreation = paidAtCreation,
                    RehearsalId = rehearsalId,
                    TaxCode = taxCode,
                    CreatedAt = now
                };
                var savedFee = await _feeRepo.AddAsync(fee, innerCt);

                // GL accrual: Debit MemberReceivable gross / Credit Income net
                // (+ Credit Tax Collected when the fee is taxable while tax applies).
                var accrualLines = new List<Transaction>
                {
                    new()
                    {
                        Id = Guid.NewGuid(),
                        Date = rehearsal.Date,
                        AccountId = SystemAccounts.MemberReceivableId,
                        DebitAmount = grossAmount,
                        CreditAmount = 0m,
                        GLAccount = SystemAccounts.MemberReceivableNumber,
                        MemberId = item.MemberId,
                        FeeId = savedFee.Id,
                        TaxCode = taxCode,
                        Description = "Attendance fee accrual",
                        CreatedAt = now
                    },
                    new()
                    {
                        Id = Guid.NewGuid(),
                        Date = rehearsal.Date,
                        AccountId = incomeAccount.Id,
                        DebitAmount = 0m,
                        CreditAmount = incomeAmount,
                        GLAccount = incomeAccount.AccountNumber,
                        MemberId = item.MemberId,
                        FeeId = savedFee.Id,
                        TaxCode = taxCode,
                        Description = "Attendance fee income",
                        CreatedAt = now
                    }
                };

                if (taxAmount != 0m)
                {
                    accrualLines.Add(new Transaction
                    {
                        Id = Guid.NewGuid(),
                        Date = rehearsal.Date,
                        AccountId = SystemAccounts.TaxCollectedId,
                        DebitAmount = 0m,
                        CreditAmount = taxAmount,
                        GLAccount = SystemAccounts.TaxCollectedNumber,
                        MemberId = item.MemberId,
                        FeeId = savedFee.Id,
                        TaxCode = taxCode,
                        Description = "Tax collected — attendance fee",
                        CreatedAt = now
                    });
                }

                await _glRepo.AddBalancedSetAsync(accrualLines, innerCt);

                // Audit the fee accrual (spec 028, US8 / FR-026) — every financial posting path
                // leaves an audit-trail entry, written inside this same transaction so a rollback
                // takes the audit row with it.
                await _audit.LogAsync(
                    nameof(Fee), savedFee.Id, AuditAction.Create,
                    oldValue: null,
                    newValue: $"Attendance fee {MoneyFormatter.Format(settings.AttendanceFee)} accrued for member {item.MemberId} (rehearsal {rehearsalId})",
                    ct: innerCt);

                if (paidAtCreation)
                {
                    // Each member keeps a Payment record of their own fee, so their payment
                    // history is unchanged; the GL side is the single cash receipt below.
                    var payment = new Payment
                    {
                        Id = Guid.NewGuid(),
                        MemberId = item.MemberId,
                        Date = rehearsal.Date,
                        Amount = grossAmount,
                        PaymentMethod = PaymentMethod.Cash,
                        PaymentType = PaymentType.Attendance,
                        CreatedAt = now,
                        UpdatedAt = now
                    };
                    var savedPayment = await _paymentRepo.AddAsync(payment, innerCt);
                    paidFees.Add((item.MemberId, savedFee.Id, savedPayment.Id));

                    // Audit the automatic payment too (spec 028, US8 / FR-026).
                    await _audit.LogAsync(
                        nameof(Payment), savedPayment.Id, AuditAction.Create,
                        oldValue: null,
                        newValue: $"Attendance fee payment {MoneyFormatter.Format(settings.AttendanceFee)} from member {item.MemberId} on {rehearsal.Date:yyyy-MM-dd}",
                        ct: innerCt);
                }
            }

            await PostCashReceiptAsync(rehearsal, paidFees, grossAmount, receipt, differenceAccount, innerCt);

            if (attendanceRecords.Count > 0)
                await _attendanceRepo.AddBatchAsync(attendanceRecords, innerCt);

        }, ct);

        // Freeze attendance rate after the transaction commits
        await _rehearsalService.FreezeAttendanceRateAsync(rehearsalId, rehearsal.Date, presentCount, ct);
    }

    /// <summary>
    /// Posts the rehearsal's single cash receipt (issue #404): Debit Petty Cash for the cash
    /// received, Credit MemberReceivable for each paid fee, and the difference — a shortfall
    /// debited, an overage credited — to <paramref name="differenceAccount"/>. Posts nothing
    /// when no fee was paid and no cash was received.
    /// </summary>
    private async Task PostCashReceiptAsync(
        Rehearsal rehearsal,
        IReadOnlyList<(Guid MemberId, Guid FeeId, Guid PaymentId)> paidFees,
        decimal feeAmount,
        AttendanceCashReceipt? receipt,
        Account? differenceAccount,
        CancellationToken ct)
    {
        var feesDue = feeAmount * paidFees.Count;
        var amountReceived = receipt?.AmountReceived ?? feesDue;
        var difference = amountReceived - feesDue;

        if (feesDue == 0m && amountReceived == 0m)
            return;

        if (difference != 0m && differenceAccount is null)
            throw new ValidationException(
                _localizer.Get<ValidationResource>("Validation_Attendance_DifferenceAccountRequired"),
                nameof(AttendanceCashReceipt), nameof(RecordBatchAsync), rehearsal.Id);

        var now = DateTime.UtcNow;
        var description = $"Attendance fees received — rehearsal {rehearsal.Date:yyyy-MM-dd}";

        var entry = await _journalRepo.AddAsync(new JournalEntry
        {
            Id = Guid.NewGuid(),
            Type = JournalEntryType.AttendanceReceipt,
            Date = rehearsal.Date,
            Description = description,
            CreatedAt = now
        }, ct);

        var lines = new List<Transaction>();

        if (amountReceived != 0m)
            lines.Add(ReceiptLine(entry, rehearsal.Date, SystemAccounts.CashId, SystemAccounts.CashNumber,
                amountReceived, 0m, description, now));

        foreach (var (memberId, feeId, paymentId) in paidFees)
        {
            var line = ReceiptLine(entry, rehearsal.Date, SystemAccounts.MemberReceivableId, SystemAccounts.MemberReceivableNumber,
                0m, feeAmount, "Attendance fee receivable cleared", now);
            line.MemberId = memberId;
            line.FeeId = feeId;
            line.PaymentId = paymentId;
            lines.Add(line);
        }

        if (difference < 0m)
            lines.Add(ReceiptLine(entry, rehearsal.Date, differenceAccount!.Id, differenceAccount.AccountNumber,
                -difference, 0m, "Attendance cash shortfall", now));
        else if (difference > 0m)
            lines.Add(ReceiptLine(entry, rehearsal.Date, differenceAccount!.Id, differenceAccount.AccountNumber,
                0m, difference, "Attendance cash overage", now));

        await _glRepo.AddBalancedSetAsync(lines, ct);

        await _audit.LogAsync(
            nameof(JournalEntry), entry.Id, AuditAction.Create,
            oldValue: null,
            newValue: difference == 0m
                ? $"Attendance cash receipt {MoneyFormatter.Format(amountReceived)} for rehearsal {rehearsal.Id}"
                : $"Attendance cash receipt {MoneyFormatter.Format(amountReceived)} for rehearsal {rehearsal.Id}; fees due {MoneyFormatter.Format(feesDue)}, difference posted to {differenceAccount!.AccountNumber}",
            ct: ct);
    }

    private static Transaction ReceiptLine(
        JournalEntry entry, DateTime date, Guid accountId, string accountNumber,
        decimal debit, decimal credit, string description, DateTime now) => new()
    {
        Id = Guid.NewGuid(),
        Date = date,
        AccountId = accountId,
        DebitAmount = debit,
        CreditAmount = credit,
        GLAccount = accountNumber,
        JournalEntryId = entry.Id,
        Description = description,
        CreatedAt = now
    };

    /// <summary>A cash receipt's difference may go to any income or expense account.</summary>
    private static bool IsDifferenceAccount(Account account) =>
        account.Type is AccountType.Income or AccountType.Expense;

    /// <summary>
    /// The attendance fee's tax treatment and amounts. Under Exclusive entry mode
    /// settings.AttendanceFee is the net and tax is added on top; under Inclusive it is the gross
    /// and tax is split back out. Fee.Amount, the receivable and the cash receipt all carry the
    /// gross; the income line the net (issue #354).
    /// </summary>
    private static (TaxCode? TaxCode, decimal Gross, decimal Income, decimal Tax) SplitFee(Entities.Settings settings)
    {
        var taxCode = settings.IsTaxApplicable
            ? settings.AttendanceFeeTaxCode ?? TaxCode.TaxExempt
            : (TaxCode?)null;

        var (gross, income, tax) = taxCode == TaxCode.Taxable
            ? TaxCalculator.Split(settings.AttendanceFee, settings.TaxEntryMode, settings.TaxRate ?? 0m,
                CurrencyCatalog.Get(settings.CurrencyCode).MinorUnitDigits)
            : (settings.AttendanceFee, settings.AttendanceFee, 0m);

        return (taxCode, gross, income, tax);
    }
}
