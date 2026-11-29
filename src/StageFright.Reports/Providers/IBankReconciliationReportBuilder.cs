using StageFright.Reports.Models;

namespace StageFright.Reports.Providers;

/// <summary>
/// Builds the printable report for one bank reconciliation. It is not an
/// <see cref="Registry.IReportProvider"/>: a reconciliation report is printed from the
/// reconciliation screen (Finance → Bank Reconciliation), never from the Reports menu.
/// </summary>
public interface IBankReconciliationReportBuilder
{
    /// <summary>
    /// Returns the reconciliation's conventional adjusted-balance report, as at its statement date.
    /// Throws <see cref="Core.Exceptions.EntityNotFoundException"/> when the reconciliation does not exist.
    /// </summary>
    Task<ReportData> BuildAsync(Guid reconciliationId, CancellationToken ct = default);
}
