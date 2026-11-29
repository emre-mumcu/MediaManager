using MediaManager.Infrastructure.Persistence;
using MediaManager.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace MediaManager.Infrastructure.Tests.Persistence;

/// <summary>P0 §11, Risks.md S16: var olan veritabanında migration öncesi yedek alınır.</summary>
public sealed class DatabaseMigratorTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static readonly DateTimeOffset Now = new(2026, 11, 29, 14, 5, 9, TimeSpan.Zero);

    [Fact]
    public async Task New_database_is_created_without_backup()
    {
        using var database = await TestDatabase.CreateAsync(migrate: false);

        var backup = await MigrateAsync(database);

        Assert.Null(backup);
        Assert.Empty(Directory.GetFiles(database.Paths.Backups));
        await AssertTablesExistAsync(database, "ServerSetting", "BackgroundJob", "AuditLog");
    }

    [Fact]
    public async Task Existing_database_with_pending_migrations_is_backed_up_first()
    {
        using var database = await TestDatabase.CreateAsync(migrate: false);
        await using (var context = database.CreateContext())
        {
            await context.Database.ExecuteSqlRawAsync("CREATE TABLE LegacyData (Value TEXT); INSERT INTO LegacyData VALUES ('korunmalı');", Ct);
        }

        var backup = await MigrateAsync(database);

        Assert.NotNull(backup);
        Assert.Equal(Path.Combine(database.Paths.Backups, "mm-premigration-20261129-140509.db"), backup);
        Assert.Equal("korunmalı", await ReadLegacyValueAsync(backup));
        await AssertTablesExistAsync(database, "ServerSetting");
    }

    [Fact]
    public async Task Up_to_date_database_is_left_alone()
    {
        using var database = await TestDatabase.CreateAsync(migrate: true);

        var backup = await MigrateAsync(database);

        Assert.Null(backup);
        Assert.Empty(Directory.GetFiles(database.Paths.Backups));
    }

    private static async Task<string?> MigrateAsync(TestDatabase database)
    {
        await using var context = database.CreateContext();
        var migrator = new DatabaseMigrator(context, database.Paths, new FixedTimeProvider(Now), NullLogger<DatabaseMigrator>.Instance);
        return await migrator.MigrateAsync(Ct);
    }

    private static async Task AssertTablesExistAsync(TestDatabase database, params string[] tables)
    {
        await using var context = database.CreateContext();
        foreach (var table in tables)
        {
            var count = await context.Database
                .SqlQuery<int>($"SELECT COUNT(*) AS Value FROM sqlite_master WHERE type = 'table' AND name = {table}")
                .SingleAsync(Ct);
            Assert.True(count == 1, $"Tablo bulunamadı: {table}");
        }
    }

    private static async Task<string?> ReadLegacyValueAsync(string backupPath)
    {
        await using var connection = new SqliteConnection($"Data Source={backupPath};Mode=ReadOnly;Pooling=False");
        await connection.OpenAsync(Ct);
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT Value FROM LegacyData;";
        return (string?)await command.ExecuteScalarAsync(Ct);
    }

    private sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
