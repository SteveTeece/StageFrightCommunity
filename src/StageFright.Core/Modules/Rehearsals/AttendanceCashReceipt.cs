namespace StageFright.Core.Modules.Rehearsals;

/// <summary>
/// The cash the user confirmed was actually received for a rehearsal's paid attendance fees
/// (issue #404). Posted as one cash receipt: a single Petty Cash debit for
/// <see cref="AmountReceived"/>, with any difference from the fees due posted to
/// <see cref="DifferenceAccountId"/>.
/// </summary>
public record AttendanceCashReceipt
{
    /// <summary>The cash actually received. Must not be negative.</summary>
    public decimal AmountReceived { get; init; }

    /// <summary>
    /// The income or expense account the difference between the fees due and
    /// <see cref="AmountReceived"/> is posted to. Required when the two differ; ignored otherwise.
    /// </summary>
    public Guid? DifferenceAccountId { get; init; }
}
