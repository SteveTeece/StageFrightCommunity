namespace StageFright.Core.Tests;

/// <summary>
/// Serialises every Core test that mutates the process-wide
/// <see cref="StageFright.Core.Localization.MoneyFormatter"/> currency. Because
/// <c>MoneyFormatter.Configure</c> sets static state, a test that configures one currency must
/// not run alongside another that configures a different one. Classes in this collection run
/// one at a time and never alongside another collection.
/// </summary>
[CollectionDefinition("MoneyFormatterState", DisableParallelization = true)]
public sealed class MoneyFormatterStateCollection;
