using StageFright.Core.Contracts;
using StageFright.Core.Entities;
using StageFright.Core.Enums;
using StageFright.Core.Exceptions;
using StageFright.Core.Localization;
using StageFright.Reports.Models;
using StageFright.Reports.Resources;

namespace StageFright.Reports.Providers;

/// <summary>
/// The printable report for one bank reconciliation, in the conventional adjusted-balance form
/// (spec 028 US5, FR-013…FR-015): balance per bank statement, adjusted by outstanding deposits
/// (added) and outstanding payments (deducted) to an adjusted bank balance, reconciled to the
/// balance per the general ledger as at the statement date. Both balances are shown and the
/// reconciled residual shows they agree. Outstanding items are carried into the arithmetic,
/// not merely listed.
/// <para>
/// Any reconciliation can be printed, including a past one. Its outstanding items are those as
/// at its own statement date: bank-account transactions dated on or before that date that this
/// reconciliation and the earlier ones had not cleared. An item a later reconciliation cleared
/// still counts as outstanding here, so a past reconciliation prints the same figures it was
/// finalised with.
/// </para>
/// </summary>
public class BankReconciliationReportBuilder : IBankReconciliationReportBuilder
{
    private readonly IBankReconciliationRepository _reconciliations;
    private readonly IGLRepository _gl;
    private readonly ILocalizer _localizer;

    public BankReconciliationReportBuilder(
        IBankReconciliationRepository reconciliations,
        IGLRepository gl,
        ILocalizer localizer)
    {
        _reconciliations = reconciliations;
        _gl = gl;
        _localizer = localizer;
    }

    public async Task<ReportData> BuildAsync(Guid reconciliationId, CancellationToken ct = default)
    {
        var reconciliation = await _reconciliations.GetByIdAsync(reconciliationId, ct)
            ?? throw new EntityNotFoundException(nameof(BankReconciliation), reconciliationId, "BankReconciliationReportBuilder.BuildAsync");

        var account = reconciliation.Account
            ?? throw new EntityNotFoundException(nameof(Account), reconciliation.AccountId, "BankReconciliationReportBuilder.BuildAsync");

        var statementDate = reconciliation.StatementDate;
        var outstanding = await GetOutstandingAsync(reconciliation, ct);
        var outstandingDeposits = outstanding.Where(t => t.DebitAmount != 0m).ToList();
        var outstandingPayments = outstanding.Where(t => t.CreditAmount != 0m).ToList();

        var depositsTotal = outstandingDeposits.Sum(t => t.DebitAmount);
        var paymentsTotal = outstandingPayments.Sum(t => t.CreditAmount);

        var statementBalance = reconciliation.StatementClosingBalance;
        var adjustedBankBalance = statementBalance + depositsTotal - paymentsTotal;
        var ledgerBalance = await _gl.GetAccountBalanceAsync(account.Id, statementDate, ct);
        var residual = adjustedBankBalance - ledgerBalance;

        var rows = new List<ReportRow>
        {
            BalanceRow("Reports_BankReconciliation_BalancePerBankStatement", statementBalance)
        };
        rows.AddRange(outstandingDeposits.Select(DepositDetailRow));
        rows.Add(DepositSubtotalRow("Reports_BankReconciliation_AddOutstandingDeposits", depositsTotal));
        rows.AddRange(outstandingPayments.Select(PaymentDetailRow));
        rows.Add(BalanceRow("Reports_BankReconciliation_LessOutstandingPayments", paymentsTotal));
        rows.Add(BalanceRow("Reports_BankReconciliation_AdjustedBankBalance", adjustedBankBalance));
        rows.Add(BalanceRow("Reports_BankReconciliation_BalancePerGeneralLedger", ledgerBalance));
        rows.Add(BalanceRow("Reports_BankReconciliation_Reconciled", residual));

        return new ReportData
        {
            Title = _localizer.Get<ReportsResource>("Reports_BankReconciliation_Name"),
            SubTitle = _localizer.Get<ReportsResource>(
                "Reports_BankReconciliation_AccountHeader",
                account.Name,
                account.AccountNumber,
                statementDate.ToString("d MMMM yyyy"),
                _localizer.Enum(reconciliation.Status)),
            GeneratedAt = DateTime.UtcNow,
            BasisOfAccounting = _localizer.Get<ReportsResource>("Reports_Common_BasisOfAccounting"),
            Columns =
            [
                new ReportColumn { Header = _localizer.Get<ReportsResource>("Reports_Column_Date"), Alignment = ReportColumnAlignment.Left },
                new ReportColumn { Header = _localizer.Get<ReportsResource>("Reports_Column_Description"), Alignment = ReportColumnAlignment.Left },
                new ReportColumn { Header = _localizer.Get<ReportsResource>("Reports_BankReconciliation_DepositColumn"), Alignment = ReportColumnAlignment.Right },
                new ReportColumn { Header = _localizer.Get<ReportsResource>("Reports_BankReconciliation_PaymentColumn"), Alignment = ReportColumnAlignment.Right }
            ],
            Sections = [new ReportSection { Rows = rows }]
        };
    }

    // Outstanding as at the statement date: transactions no reconciliation has cleared, plus
    // those cleared by a reconciliation recorded after this one. Bank-account debits are
    // deposits in transit; credits are unpresented payments.
    private async Task<List<Transaction>> GetOutstandingAsync(BankReconciliation reconciliation, CancellationToken ct)
    {
        var statementDate = reconciliation.StatementDate;
        var outstanding = (await _gl.GetUnreconciledByAccountAsync(reconciliation.AccountId, statementDate, ct)).ToList();

        // GetByAccountAsync lists the newest first, so the ones before this reconciliation are later.
        var history = await _reconciliations.GetByAccountAsync(reconciliation.AccountId, ct);
        foreach (var later in history.TakeWhile(r => r.Id != reconciliation.Id))
        {
            var withLines = await _reconciliations.GetByIdAsync(later.Id, ct);
            if (withLines is null)
                continue;

            outstanding.AddRange(withLines.Lines
                .Select(l => l.Transaction)
                .OfType<Transaction>()
                .Where(t => t.Date <= statementDate));
        }

        return outstanding
            .OrderBy(t => t.Date)
            .ThenBy(t => t.CreatedAt)
            .ToList();
    }

    // Label/amount summary line — amount in the Payment (last) column, matching this report's
    // label-row convention.
    private ReportRow BalanceRow(string labelKey, decimal amount) => new()
    {
        Cells = [string.Empty, _localizer.Get<ReportsResource>(labelKey), string.Empty, MoneyFormatter.Format(amount)],
        IsEmphasized = true
    };

    // Outstanding-deposit subtotal — amount in the Deposit column, below the itemised deposits.
    private ReportRow DepositSubtotalRow(string labelKey, decimal amount) => new()
    {
        Cells = [string.Empty, _localizer.Get<ReportsResource>(labelKey), MoneyFormatter.Format(amount), string.Empty],
        IsEmphasized = true
    };

    private static ReportRow DepositDetailRow(Transaction txn) => new()
    {
        Cells =
        [
            txn.Date.ToString("yyyy-MM-dd"),
            txn.Description ?? string.Empty,
            MoneyFormatter.Format(txn.DebitAmount),
            string.Empty
        ]
    };

    private static ReportRow PaymentDetailRow(Transaction txn) => new()
    {
        Cells =
        [
            txn.Date.ToString("yyyy-MM-dd"),
            txn.Description ?? string.Empty,
            string.Empty,
            MoneyFormatter.Format(txn.CreditAmount)
        ]
    };
}
