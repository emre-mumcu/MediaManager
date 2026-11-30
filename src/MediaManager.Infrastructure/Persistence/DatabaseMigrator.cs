using System.Globalization;
using MediaManager.Application.Abstractions;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace MediaManager.Infrastructure.Persistence;

/// <summary>
/// Başlangıçta bekleyen migration'ları uygular. Var olan bir veritabanında migration bekliyorsa önce
/// <c>VACUUM INTO</c> ile tutarlı bir yedek alır (P0 §11, Risks.md S16).
/// </summary>
public sealed class DatabaseMigrator(
    MediaDbContext context,
    AppPaths paths,
    TimeProvider timeProvider,
    ILogger<DatabaseMigrator> logger)
{
    internal const string BackupFilePrefix = "mm-premigration-";

    /// <returns>Yedek alındıysa yedek dosyasının yolu; aksi halde <c>null</c>.</returns>
    public async Task<string?> MigrateAsync(CancellationToken cancellationToken)
    {
        var pending = (await context.Database.GetPendingMigrationsAsync(cancellationToken)).ToList();
        if (pending.Count == 0)
        {
            logger.LogDebug("Veritabanı şeması güncel");
            return null;
        }

        string? backupPath = null;
        if (DatabaseFileHasContent())
        {
            backupPath = await BackupAsync(cancellationToken);
            logger.LogInformation("Migration öncesi yedek alındı: {BackupPath}", backupPath);
        }

        await context.Database.MigrateAsync(cancellationToken);
        logger.LogInformation("Migration'lar uygulandı: {Migrations}", string.Join(", ", pending));
        return backupPath;
    }

    /// <summary>
    /// Veritabanı var ve bütün migration'lar uygulanmış mı. Komut satırı aracı (<c>reset-admin</c>) şemayı değiştirmez; eski şemayla
    /// çalışmayı reddeder. Dosya yoksa oluşturulmaz.
    /// </summary>
    public async Task<bool> IsCurrentAsync(CancellationToken cancellationToken) =>
        DatabaseFileHasContent() && !(await context.Database.GetPendingMigrationsAsync(cancellationToken)).Any();

    private bool DatabaseFileHasContent()
    {
        var file = new FileInfo(new SqliteConnectionStringBuilder(context.Database.GetConnectionString()).DataSource);
        return file.Exists && file.Length > 0;
    }

    private async Task<string> BackupAsync(CancellationToken cancellationToken)
    {
        var timestamp = timeProvider.GetUtcNow().ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
        var backupPath = Path.Combine(paths.Backups, $"{BackupFilePrefix}{timestamp}.db");

        var connection = context.Database.GetDbConnection();
        await context.Database.OpenConnectionAsync(cancellationToken);
        try
        {
            await using var command = connection.CreateCommand();
            command.CommandText = "VACUUM INTO $path;";
            command.Parameters.Add(new SqliteParameter("$path", backupPath));
            await command.ExecuteNonQueryAsync(cancellationToken);
        }
        finally
        {
            await context.Database.CloseConnectionAsync();
        }

        return backupPath;
    }
}
