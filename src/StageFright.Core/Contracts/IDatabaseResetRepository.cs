namespace StageFright.Core.Contracts;

/// <summary>
/// Deletes the whole application database and recreates it empty (Settings → About → Erase all
/// data). Every row of every table is lost, plugin tables included.
/// </summary>
public interface IDatabaseResetRepository
{
    /// <summary>
    /// Deletes the database file, then recreates the empty schema by running the core and plugin
    /// migrations, so the app can carry on as a fresh install.
    /// </summary>
    /// <exception cref="Exceptions.DataAccessException">The database could not be deleted or recreated.</exception>
    Task RecreateAsync(CancellationToken ct = default);
}
