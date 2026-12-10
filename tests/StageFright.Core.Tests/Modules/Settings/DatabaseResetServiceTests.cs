using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using StageFright.Core.Contracts;
using StageFright.Core.Exceptions;
using StageFright.Core.Localization;
using StageFright.Core.Modules.Settings;

namespace StageFright.Core.Tests.Setup;

/// <summary>
/// Unit tests for <see cref="DatabaseResetService"/> (Settings → About → Erase all data): it
/// recreates the database, puts money formatting back on the default currency and forgets the
/// display language — and resets nothing when the database could not be erased.
/// </summary>
[Collection("MoneyFormatterState")]
public sealed class DatabaseResetServiceTests : IDisposable
{
    private static readonly SupportedCurrency Yen = CurrencyCatalog.Get("JPY");

    private readonly IDatabaseResetRepository _repository = Substitute.For<IDatabaseResetRepository>();
    private readonly ILanguagePreferenceStore _languagePreferenceStore = Substitute.For<ILanguagePreferenceStore>();
    private readonly DatabaseResetService _service;

    public DatabaseResetServiceTests()
    {
        _service = new DatabaseResetService(_repository, _languagePreferenceStore, NullLogger<DatabaseResetService>.Instance);
        MoneyFormatter.Configure(Yen);
    }

    public void Dispose() => MoneyFormatter.Configure(CurrencyCatalog.Default);

    [Fact]
    public async Task Should_RecreateDatabase_When_DataErased()
    {
        await _service.EraseAllDataAsync(TestContext.Current.CancellationToken);

        await _repository.Received(1).RecreateAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task Should_ResetMoneyFormattingToDefaultCurrency_When_DataErased()
    {
        await _service.EraseAllDataAsync(TestContext.Current.CancellationToken);

        Assert.Equal(CurrencyCatalog.Default.Symbol, MoneyFormatter.Symbol);
    }

    [Fact]
    public async Task Should_ForgetLanguagePreferenceAfterRecreatingDatabase_When_DataErased()
    {
        await _service.EraseAllDataAsync(TestContext.Current.CancellationToken);

        Received.InOrder(() =>
        {
            _repository.RecreateAsync(Arg.Any<CancellationToken>());
            _languagePreferenceStore.Clear();
        });
    }

    [Fact]
    public async Task Should_PropagateAndResetNothingElse_When_DatabaseCannotBeErased()
    {
        var failure = new DataAccessException("locked", "Database", "RecreateAsync");
        _repository.RecreateAsync(Arg.Any<CancellationToken>()).ThrowsAsync(failure);

        var thrown = await Assert.ThrowsAsync<DataAccessException>(
            () => _service.EraseAllDataAsync(TestContext.Current.CancellationToken));

        Assert.Same(failure, thrown);
        _languagePreferenceStore.DidNotReceive().Clear();
        Assert.Equal(Yen.Symbol, MoneyFormatter.Symbol);
    }
}
