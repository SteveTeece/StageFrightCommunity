namespace StageFright.Core.Contracts;

/// <summary>
/// Erases all of the organisation's data and returns the app to its first-run state
/// (Settings → About → Erase all data).
/// </summary>
public interface IDatabaseResetService
{
    /// <summary>
    /// Deletes the whole database and recreates it empty, puts money formatting back on the
    /// default currency and forgets the recorded display language, so the next load of the app
    /// starts the first-run flow (language, restore, setup wizard) exactly like a new install.
    /// </summary>
    /// <exception cref="Exceptions.DataAccessException">The database could not be erased; nothing else was reset.</exception>
    Task EraseAllDataAsync(CancellationToken ct = default);
}
