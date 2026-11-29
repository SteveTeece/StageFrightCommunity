using NSubstitute;
using StageFright.Core.Contracts;
using StageFright.Core.Entities;
using StageFright.Core.Enums;
using StageFright.Core.Exceptions;
using StageFright.Core.Localization;
using StageFright.Reports.Models;
using StageFright.Reports.Providers;
using StageFright.Reports.Resources;

namespace StageFright.Reports.Tests;

/// <summary>
/// Tests for BankReconciliationReportBuilder — the printable report for one reconciliation, in
/// the conventional adjusted-balance layout (spec 028 US5, FR-013…FR-015):
/// - Title, account/statement subtitle and the shared basis-of-accounting line
/// - "Balance per bank statement" and "Balance per general ledger" both shown (FR-013)
/// - Outstanding deposits / payments listed AND carried into the adjusted-bank-balance
///   arithmetic, not merely listed (FR-014)
/// - Adjusted bank balance equals the ledger balance; the reconciled residual is zero (SC-008)
/// - A past reconciliation counts items a later one cleared as outstanding at its own date
/// - An unknown reconciliation id throws EntityNotFoundException
/// </summary>
public class BankReconciliationReportBuilderTests
{
    private readonly IBankReconciliationRepository _recRepo = Substitute.For<IBankReconciliationRepository>();
    private readonly IGLRepository _gl = Substitute.For<IGLRepository>();
    private readonly BankReconciliationReportBuilder _sut;

    private static readonly Guid AccountId = Guid.NewGuid();
    private static readonly DateTime StatementDate = new(2026, 6, 30, 0, 0, 0, DateTimeKind.Utc);
    private static readonly Account Bank = new()
    {
        Id = AccountId, Name = "Operating Account", Type = AccountType.Asset, AccountNumber = "1150",
        IsBankAccount = true, CreatedAt = DateTime.UtcNow
    };

    public BankReconciliationReportBuilderTests()
    {
        _gl.GetUnreconciledByAccountAsync(Arg.Any<Guid>(), Arg.Any<DateTime?>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<Transaction>>(new List<Transaction>()));
        _gl.GetAccountBalanceAsync(Arg.Any<Guid>(), Arg.Any<DateTime>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(0m));

        _sut = new BankReconciliationReportBuilder(_recRepo, _gl, RealLocalizer.Instance);
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    // --- Header ---

    [Fact]
    public async Task Should_TitleReportAndNameAccountStatementAndStatus_When_Built()
    {
        var rec = SetupReconciliation(closing: 150m, ledgerBalance: 150m);

        var report = await _sut.BuildAsync(rec.Id, Ct);

        Assert.Equal(Label("Reports_BankReconciliation_Name"), report.Title);
        Assert.Contains("Operating Account", report.SubTitle);
        Assert.Contains("1150", report.SubTitle);
        Assert.Contains("30 June 2026", report.SubTitle);
        Assert.Contains(ReconciliationStatus.Finalised.LocalizeEnum(), report.SubTitle);
        Assert.Equal(Label("Reports_Common_BasisOfAccounting"), report.BasisOfAccounting);
        Assert.Single(report.Sections);
    }

    [Fact]
    public async Task Should_ThrowEntityNotFound_When_ReconciliationDoesNotExist()
    {
        var missing = Guid.NewGuid();
        _recRepo.GetByIdAsync(missing, Arg.Any<CancellationToken>()).Returns((BankReconciliation?)null);

        await Assert.ThrowsAsync<EntityNotFoundException>(() => _sut.BuildAsync(missing, Ct));
    }

    // --- Conventional adjusted-balance layout ---

    [Fact]
    public async Task Should_ShowBankStatementAndGeneralLedgerBalances_When_Built()
    {
        var rec = SetupReconciliation(closing: 150m, ledgerBalance: 150m);

        var section = (await _sut.BuildAsync(rec.Id, Ct)).Sections[0];

        Assert.Equal(MoneyFormatter.Format(150m), AmountFor(section, "Reports_BankReconciliation_BalancePerBankStatement"));
        Assert.Equal(MoneyFormatter.Format(150m), AmountFor(section, "Reports_BankReconciliation_BalancePerGeneralLedger"));
    }

    [Fact]
    public async Task Should_ListOutstandingItemsAndCarryThemIntoAdjustedBalance_When_ItemsAreOutstanding()
    {
        // Statement 150; outstanding deposit 40, outstanding payment 25 → adjusted 165 == ledger 165.
        var rec = SetupReconciliation(closing: 150m, ledgerBalance: 165m,
            outstanding:
            [
                MakeTransaction(debit: 40m, description: "Deposit in transit"),
                MakeTransaction(credit: 25m, description: "Unpresented cheque")
            ]);

        var section = (await _sut.BuildAsync(rec.Id, Ct)).Sections[0];

        Assert.Contains(section.Rows, r => r.Cells[1] == "Deposit in transit" && r.Cells[2] == MoneyFormatter.Format(40m));
        Assert.Contains(section.Rows, r => r.Cells[1] == "Unpresented cheque" && r.Cells[3] == MoneyFormatter.Format(25m));
        Assert.Equal(MoneyFormatter.Format(40m), DepositFor(section, "Reports_BankReconciliation_AddOutstandingDeposits"));
        Assert.Equal(MoneyFormatter.Format(25m), AmountFor(section, "Reports_BankReconciliation_LessOutstandingPayments"));
        Assert.Equal(MoneyFormatter.Format(165m), AmountFor(section, "Reports_BankReconciliation_AdjustedBankBalance"));
        Assert.Equal(MoneyFormatter.Format(0m), AmountFor(section, "Reports_BankReconciliation_Reconciled"));
        Assert.True(RowFor(section, "Reports_BankReconciliation_Reconciled").IsEmphasized);
    }

    [Fact]
    public async Task Should_StillShowBothBalancesAndProveAgreement_When_NothingIsOutstanding()
    {
        var rec = SetupReconciliation(closing: 150m, ledgerBalance: 150m);

        var section = (await _sut.BuildAsync(rec.Id, Ct)).Sections[0];

        Assert.Equal(MoneyFormatter.Format(150m), AmountFor(section, "Reports_BankReconciliation_AdjustedBankBalance"));
        Assert.Equal(MoneyFormatter.Format(0m), DepositFor(section, "Reports_BankReconciliation_AddOutstandingDeposits"));
        Assert.Equal(MoneyFormatter.Format(0m), AmountFor(section, "Reports_BankReconciliation_LessOutstandingPayments"));
        Assert.Equal(MoneyFormatter.Format(0m), AmountFor(section, "Reports_BankReconciliation_Reconciled"));
    }

    // --- Past reconciliations ---

    [Fact]
    public async Task Should_CountItemsClearedByLaterReconciliationAsOutstanding_When_PastReconciliationBuilt()
    {
        // The June deposit in transit was cleared by July's reconciliation, so today it is not
        // "unreconciled" — but at 30 June it was outstanding and June's report must still show it.
        var inTransit = MakeTransaction(debit: 40m, description: "Deposit in transit");
        var julyOnly = MakeTransaction(debit: 70m, description: "July deposit", date: StatementDate.AddDays(5));
        var june = SetupReconciliation(closing: 150m, ledgerBalance: 190m);
        var july = MakeReconciliation(StatementDate.AddMonths(1), closing: 260m, cleared: [inTransit, julyOnly]);
        _recRepo.GetByIdAsync(july.Id, Arg.Any<CancellationToken>()).Returns(july);
        _recRepo.GetByAccountAsync(AccountId, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<BankReconciliation>>(new List<BankReconciliation> { july, june }));

        var section = (await _sut.BuildAsync(june.Id, Ct)).Sections[0];

        Assert.Contains(section.Rows, r => r.Cells[1] == "Deposit in transit");
        Assert.DoesNotContain(section.Rows, r => r.Cells[1] == "July deposit");
        Assert.Equal(MoneyFormatter.Format(40m), DepositFor(section, "Reports_BankReconciliation_AddOutstandingDeposits"));
        Assert.Equal(MoneyFormatter.Format(0m), AmountFor(section, "Reports_BankReconciliation_Reconciled"));
    }

    [Fact]
    public async Task Should_IgnoreEarlierReconciliations_When_LatestReconciliationBuilt()
    {
        var clearedInMay = MakeTransaction(debit: 90m, description: "May deposit", date: StatementDate.AddMonths(-1));
        var may = MakeReconciliation(StatementDate.AddMonths(-1), closing: 90m, cleared: [clearedInMay]);
        var june = SetupReconciliation(closing: 150m, ledgerBalance: 150m);
        _recRepo.GetByAccountAsync(AccountId, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<BankReconciliation>>(new List<BankReconciliation> { june, may }));

        var section = (await _sut.BuildAsync(june.Id, Ct)).Sections[0];

        Assert.DoesNotContain(section.Rows, r => r.Cells[1] == "May deposit");
        await _recRepo.DidNotReceive().GetByIdAsync(may.Id, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Should_SkipLaterReconciliation_When_ItCannotBeReloaded()
    {
        var june = SetupReconciliation(closing: 150m, ledgerBalance: 150m);
        var july = MakeReconciliation(StatementDate.AddMonths(1), closing: 150m, cleared: []);
        _recRepo.GetByIdAsync(july.Id, Arg.Any<CancellationToken>()).Returns((BankReconciliation?)null);
        _recRepo.GetByAccountAsync(AccountId, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<BankReconciliation>>(new List<BankReconciliation> { july, june }));

        var section = (await _sut.BuildAsync(june.Id, Ct)).Sections[0];

        Assert.Equal(MoneyFormatter.Format(0m), AmountFor(section, "Reports_BankReconciliation_Reconciled"));
    }

    // --- Helpers ---

    private static string Label(string key) => RealLocalizer.Instance.Get<ReportsResource>(key);

    private static ReportRow RowFor(ReportSection section, string labelKey) =>
        section.Rows.Single(r => r.Cells.Count > 1 && r.Cells[1] == Label(labelKey));

    // Balance lines carry their amount in the last (Payment) column; the outstanding-deposit
    // subtotal carries it in the Deposit column.
    private static string AmountFor(ReportSection section, string labelKey) => RowFor(section, labelKey).Cells[3];

    private static string DepositFor(ReportSection section, string labelKey) => RowFor(section, labelKey).Cells[2];

    private BankReconciliation SetupReconciliation(decimal closing, decimal ledgerBalance, Transaction[]? outstanding = null)
    {
        var rec = MakeReconciliation(StatementDate, closing, cleared: [MakeTransaction(debit: closing)]);

        _recRepo.GetByIdAsync(rec.Id, Arg.Any<CancellationToken>()).Returns(rec);
        _recRepo.GetByAccountAsync(AccountId, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<BankReconciliation>>(new List<BankReconciliation> { rec }));
        _gl.GetAccountBalanceAsync(AccountId, StatementDate, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(ledgerBalance));
        _gl.GetUnreconciledByAccountAsync(AccountId, StatementDate, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<Transaction>>(new List<Transaction>(outstanding ?? [])));
        return rec;
    }

    private static BankReconciliation MakeReconciliation(DateTime statementDate, decimal closing, Transaction[] cleared)
    {
        var id = Guid.NewGuid();
        return new BankReconciliation
        {
            Id = id,
            AccountId = AccountId,
            Account = Bank,
            StatementDate = statementDate,
            OpeningBalance = 0m,
            StatementClosingBalance = closing,
            Status = ReconciliationStatus.Finalised,
            Lines = cleared.Select(t => new ReconciliationLine
            {
                Id = Guid.NewGuid(), ReconciliationId = id,
                TransactionId = t.Id, Transaction = t, CreatedAt = DateTime.UtcNow
            }).ToList()
        };
    }

    private static Transaction MakeTransaction(decimal debit = 0m, decimal credit = 0m,
        string? description = null, DateTime? date = null) => new()
    {
        Id = Guid.NewGuid(), AccountId = AccountId, Date = date ?? StatementDate.AddDays(-7),
        DebitAmount = debit, CreditAmount = credit, GLAccount = "1150",
        Description = description ?? (debit != 0m ? "Deposit" : "Payment"), CreatedAt = DateTime.UtcNow
    };
}
