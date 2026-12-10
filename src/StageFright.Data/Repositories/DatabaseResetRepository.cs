using Microsoft.EntityFrameworkCore;
using StageFright.Core.Contracts;
using StageFright.Core.Exceptions;
using StageFright.Data.PluginData;

namespace StageFright.Data.Repositories;

/// <summary>
/// Deletes the SQLite database file and recreates it empty (Settings → About → Erase all data).
/// EF Core's SQLite <c>EnsureDeleted</c> clears the connection pool before deleting the file, so
/// pooled connections never keep it locked. The core migrations then rebuild the schema and its
/// seeded rows, and the plugin migrations rebuild any plugin tables, as at startup.
/// </summary>
public class DatabaseResetRepository : IDatabaseResetRepository
{
    private readonly StageFrightDbContext _db;
    private readonly PluginMigrationRunner _pluginMigrations;

    public DatabaseResetRepository(StageFrightDbContext db, PluginMigrationRunner pluginMigrations)
    {
        _db = db;
        _pluginMigrations = pluginMigrations;
    }

    public async Task RecreateAsync(CancellationToken ct = default)
    {
        try
        {
            _db.ChangeTracker.Clear();
            await _db.Database.EnsureDeletedAsync(ct);
            await _db.Database.MigrateAsync(ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            throw new DataAccessException(
                $"Failed to erase the database: {ex.Message}", "Database", nameof(RecreateAsync), null, ex);
        }

        // Never throws: a failing plugin is logged and skipped, exactly as at startup.
        await _pluginMigrations.RunAsync(ct);
    }
}
