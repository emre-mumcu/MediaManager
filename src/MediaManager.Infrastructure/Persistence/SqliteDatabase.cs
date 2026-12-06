using MediaManager.Infrastructure.Persistence.Sqlite;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace MediaManager.Infrastructure.Persistence;

/// <summary>SQLite bağlantı dizesi ve <see cref="MediaDbContext"/> seçenekleri için tek kaynak.</summary>
internal static class SqliteDatabase
{
    internal const string FileName = "mediamanager.db";

    public static string ConnectionString(string databasePath) =>
        new SqliteConnectionStringBuilder
        {
            DataSource = databasePath,
            Mode = SqliteOpenMode.ReadWriteCreate,
            Pooling = true,
        }.ToString();

    /// <summary>
    /// Birden çok koleksiyon yükleyen sorgular varsayılan olarak bölünür (öğe + dosyalar + türler + kişiler …): tek sorguda kartezyen
    /// çoğalma olmaz ve EF uyarısı çıkmaz. Sorgular kısa ve aynı bağlantıdadır.
    /// </summary>
    public static DbContextOptionsBuilder Configure(DbContextOptionsBuilder options, string databasePath) =>
        options
            .UseSqlite(ConnectionString(databasePath), sqlite => sqlite.UseQuerySplittingBehavior(QuerySplittingBehavior.SplitQuery))
            .AddInterceptors(new SqliteConnectionSetupInterceptor(), new Search.SearchIndexInterceptor());
}
