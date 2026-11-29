using System.Data.Common;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace MediaManager.Infrastructure.Persistence.Sqlite;

/// <summary>
/// Her bağlantı açılışında SQLite ayarlarını uygular ve <c>MM_TR</c> collation'ını kaydeder (ADR-0017, ADR-0021).
/// Bağlantı havuzundan dönen bağlantılarda da çalışır; komutlar idempotenttir.
/// </summary>
internal sealed class SqliteConnectionSetupInterceptor : DbConnectionInterceptor
{
    internal const int BusyTimeoutMilliseconds = 5000;

    internal const string PragmaSql =
        "PRAGMA journal_mode = WAL; " +
        "PRAGMA busy_timeout = 5000; " +
        "PRAGMA foreign_keys = ON; " +
        "PRAGMA synchronous = NORMAL;";

    public override void ConnectionOpened(DbConnection connection, ConnectionEndEventData eventData) =>
        Configure((SqliteConnection)connection);

    public override Task ConnectionOpenedAsync(
        DbConnection connection,
        ConnectionEndEventData eventData,
        CancellationToken cancellationToken = default)
    {
        Configure((SqliteConnection)connection);
        return Task.CompletedTask;
    }

    internal static void Configure(SqliteConnection connection)
    {
        connection.CreateCollation(TurkishCollation.Name, TurkishCollation.Compare);

        using var command = connection.CreateCommand();
        command.CommandText = PragmaSql;
        command.ExecuteNonQuery();
    }
}
