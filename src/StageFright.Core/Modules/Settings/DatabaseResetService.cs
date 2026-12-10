using Microsoft.Extensions.Logging;
using StageFright.Core.Contracts;
using StageFright.Core.Localization;

namespace StageFright.Core.Modules.Settings;

/// <summary>
/// Erases all data (Settings → About → Erase all data). Deletes and recreates the database, then
/// resets the process-wide state that startup derived from it, so a reload of the app starts the
/// first-run flow exactly like a new install. The audit trail goes with the database, so the
/// erase is recorded in the application log only.
/// </summary>
public sealed class DatabaseResetService : IDatabaseResetService
{
    private readonly IDatabaseResetRepository _repository;
    private readonly ILanguagePreferenceStore _languagePreferenceStore;
    private readonly ILogger<DatabaseResetService> _logger;

    public DatabaseResetService(
        IDatabaseResetRepository repository,
        ILanguagePreferenceStore languagePreferenceStore,
        ILogger<DatabaseResetService> logger)
    {
        _repository = repository;
        _languagePreferenceStore = languagePreferenceStore;
        _logger = logger;
    }

    public async Task EraseAllDataAsync(CancellationToken ct = default)
    {
        _logger.LogWarning("Erasing all data: deleting and recreating the database");

        await _repository.RecreateAsync(ct);

        // Startup configured money formatting from the erased organisation's currency; a new
        // install starts on the default until the next launch reads the new settings.
        MoneyFormatter.Configure(CurrencyCatalog.Default);

        // Forget the display language too, so the first-run language screen shows again.
        _languagePreferenceStore.Clear();

        _logger.LogWarning("All data erased; the app will start the first-run setup");
    }
}
