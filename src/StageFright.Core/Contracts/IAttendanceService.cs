using StageFright.Core.Entities;
using StageFright.Core.Modules.Rehearsals;

namespace StageFright.Core.Contracts;

/// <summary>
/// Application service for recording batch attendance at a rehearsal.
/// </summary>
public interface IAttendanceService
{
    /// <summary>
    /// Records attendance for a full batch of members in a single atomic transaction, treating
    /// the cash received as exactly the attendance fees ticked as paid.
    /// Same as <see cref="RecordBatchAsync(Guid, IReadOnlyList{AttendanceBatchItem}, AttendanceCashReceipt, CancellationToken)"/>
    /// with an <see cref="AttendanceCashReceipt.AmountReceived"/> equal to the fees due.
    /// </summary>
    Task RecordBatchAsync(Guid rehearsalId, IReadOnlyList<AttendanceBatchItem> items, CancellationToken ct = default);

    /// <summary>
    /// Records attendance for a full batch of members in a single atomic transaction.
    /// For each attended active member: creates AttendanceRecord, Fee, and GL accrual.
    /// For each fee paid at creation (MarkAsUnpaid is false): creates a Payment record and a
    /// Credit to the member's receivable. Those credits, one Debit to Petty Cash for
    /// <paramref name="receipt"/>'s amount received and any difference line together make one
    /// <see cref="Enums.JournalEntryType.AttendanceReceipt"/> journal (issue #404).
    /// Inactive members are recorded in AttendanceRecord but produce no Fee.
    /// Idempotent per (rehearsalId, memberId): duplicate calls are silently skipped.
    /// Throws <see cref="Exceptions.ValidationException"/> when the amount received is negative,
    /// or differs from the fees due without a valid difference account.
    /// </summary>
    Task RecordBatchAsync(Guid rehearsalId, IReadOnlyList<AttendanceBatchItem> items, AttendanceCashReceipt receipt, CancellationToken ct = default);

    /// <summary>
    /// The amount each attended member is charged — the gross attendance fee, with tax added on
    /// top when the fee is taxable under Exclusive tax entry mode. Zero before setup.
    /// </summary>
    Task<decimal> GetFeeAmountAsync(CancellationToken ct = default);

    /// <summary>
    /// The accounts a cash receipt's difference may be posted to: every income and expense
    /// account, ordered by account number.
    /// </summary>
    Task<IReadOnlyList<Account>> GetDifferenceAccountsAsync(CancellationToken ct = default);

    /// <summary>Returns saved attendance records for a rehearsal with Member navigation loaded, ordered by member name.</summary>
    Task<IReadOnlyList<AttendanceRecord>> GetByRehearsalAsync(Guid rehearsalId, CancellationToken ct = default);

    /// <summary>
    /// Returns each member's attendance-fee paid status (Fee.PaidAtCreation) for the given
    /// rehearsal, keyed by MemberId. Members with no attendance fee (e.g. did not attend, or
    /// inactive at recording time) are omitted.
    /// </summary>
    Task<IReadOnlyDictionary<Guid, bool>> GetPaidStatusByRehearsalAsync(Guid rehearsalId, CancellationToken ct = default);
}
