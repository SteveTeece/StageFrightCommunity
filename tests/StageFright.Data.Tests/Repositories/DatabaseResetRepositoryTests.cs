using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using StageFright.Core.Entities;
using StageFright.Core.Exceptions;
using StageFright.Data.PluginData;
using StageFright.Data.Repositories;
using StageFright.Plugins.Contracts;

namespace StageFright.Data.Tests.Repositories;

/// <summary>
/// Integration tests for <see cref="DatabaseResetRepository"/> (Settings → About → Erase all
/// data) against a real SQLite file: the file is deleted and recreated empty, with the migrated
/// schema and its seeded rows, and a failure surfaces as a <see cref="DataAccessException"/>.
/// Each test uses its own folder under %TEMP%/StageFright-Tests and deletes only that folder.
/// </summary>
public sealed class DatabaseResetRepositoryTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "StageFright-Tests", Guid.NewGuid().ToString("N"));

    public DatabaseResetRepositoryTests() => Directory.CreateDirectory(_folder);

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        try
        {
            Directory.Delete(_folder, recursive: true);
        }
        catch (IOException)
        {
            // Best effort — a locked leftover in this test's own folder harms no other test.
        }
    }

    [Fact]
    public async Task Should_EraseEveryRowAndRecreateSchema_When_Recreated_Integration()
    {
        var ct = TestContext.Current.CancellationToken;
        var connectionString = $"Data Source={Path.Combine(_folder, "stagefright.db")}";
        var eventTypeId = Guid.NewGuid();

        await using (var db = CreateContext(connectionString))
        {
            await db.Database.MigrateAsync(ct);
            db.EventTypes.Add(new EventType
            {
                Id = eventTypeId, Name = "Erase me", CreatedAt = DateTime.UtcNow, UpdatedAt = DateTime.UtcNow
            });
            await db.SaveChangesAsync(ct);
        }

        await using (var db = CreateContext(connectionString))
        {
            await CreateRepository(db, connectionString).RecreateAsync(ct);
        }

        await using var check = CreateContext(connectionString);
        Assert.False(await check.EventTypes.IgnoreQueryFilters().AnyAsync(e => e.Id == eventTypeId, ct));
        Assert.Empty(await check.Database.GetPendingMigrationsAsync(ct));
        Assert.True(await check.Accounts.AnyAsync(a => a.IsSystem, ct));
        Assert.False(await check.Settings.AnyAsync(ct));
    }

    [Fact]
    public async Task Should_CreateEmptyDatabase_When_FileAlreadyMissing_Integration()
    {
        var ct = TestContext.Current.CancellationToken;
        var path = Path.Combine(_folder, "missing.db");
        var connectionString = $"Data Source={path}";

        await using (var db = CreateContext(connectionString))
        {
            await CreateRepository(db, connectionString).RecreateAsync(ct);
        }

        Assert.True(File.Exists(path));
        await using var check = CreateContext(connectionString);
        Assert.Empty(await check.Database.GetPendingMigrationsAsync(ct));
    }

    [Fact]
    public async Task Should_ThrowDataAccessException_When_DatabaseCannotBeRecreated_Integration()
    {
        var ct = TestContext.Current.CancellationToken;
        var connectionString = $"Data Source={Path.Combine(_folder, "no-such-folder", "stagefright.db")}";

        await using var db = CreateContext(connectionString);
        var ex = await Assert.ThrowsAsync<DataAccessException>(
            () => CreateRepository(db, connectionString).RecreateAsync(ct));

        Assert.Equal(nameof(DatabaseResetRepository.RecreateAsync), ex.OperationContext);
        Assert.NotNull(ex.InnerException);
    }

    private static StageFrightDbContext CreateContext(string connectionString) =>
        new(new DbContextOptionsBuilder<StageFrightDbContext>().UseSqlite(connectionString).Options);

    private static DatabaseResetRepository CreateRepository(StageFrightDbContext db, string connectionString) =>
        new(db, new PluginMigrationRunner(connectionString, Array.Empty<IDataAccessProvider>(), NullLogger<PluginMigrationRunner>.Instance));
}
