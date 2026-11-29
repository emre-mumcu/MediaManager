using MediaManager.Testing;
using Microsoft.EntityFrameworkCore;

namespace MediaManager.Infrastructure.Tests.Persistence;

/// <summary>ADR-0017: her bağlantıda SQLite ayarları uygulanır.</summary>
public sealed class SqliteConnectionSetupTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("journal_mode", "wal")]
    [InlineData("foreign_keys", "1")]
    [InlineData("busy_timeout", "5000")]
    [InlineData("synchronous", "1")] // NORMAL
    public async Task Pragma_is_applied_on_every_connection(string pragma, string expected)
    {
        using var database = await TestDatabase.CreateAsync(migrate: false);
        await using var context = database.CreateContext();

        var value = await ScalarAsync(context, $"PRAGMA {pragma};");

        Assert.Equal(expected, value, ignoreCase: true);
    }

    [Fact]
    public async Task Foreign_keys_are_enforced()
    {
        using var database = await TestDatabase.CreateAsync();
        await using var context = database.CreateContext();

        var exception = await Assert.ThrowsAnyAsync<Exception>(() => context.Database.ExecuteSqlRawAsync(
            "INSERT INTO BackgroundJob (Id, Kind, Status, Priority, ParentJobId, Progress, Attempt, MaxAttempts, CreatedAt) " +
            "VALUES ('A', 1, 1, 1, 'olmayan-ust-is', 0, 0, 3, '2026-01-01');", Ct));

        Assert.Contains("FOREIGN KEY", exception.Message, StringComparison.OrdinalIgnoreCase);
    }

    internal static async Task<string?> ScalarAsync(DbContext context, string sql)
    {
        var connection = context.Database.GetDbConnection();
        await context.Database.OpenConnectionAsync(Ct);
        try
        {
            await using var command = connection.CreateCommand();
            command.CommandText = sql;
            return Convert.ToString(await command.ExecuteScalarAsync(Ct), System.Globalization.CultureInfo.InvariantCulture);
        }
        finally
        {
            await context.Database.CloseConnectionAsync();
        }
    }
}
