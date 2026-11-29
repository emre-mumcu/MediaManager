using MediaManager.Application.Abstractions;
using MediaManager.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace MediaManager.Testing;

/// <summary>
/// Gerçek SQLite dosyası üzerinde, üretimle aynı bağlantı ayarlarıyla (pragma'lar, MM_TR collation) çalışan
/// geçici veritabanı (CLAUDE.md §7: InMemory provider kullanılmaz).
/// </summary>
public sealed class TestDatabase : IDisposable
{
    private readonly TemporaryDirectory _directory;

    private TestDatabase(TemporaryDirectory directory)
    {
        _directory = directory;
        Paths = new AppPaths(
            Root: directory.Path,
            Data: directory.Combine("Data"),
            Cache: directory.Combine("Cache"),
            Uploads: directory.Combine("Uploads"),
            Transcoding: directory.Combine("Transcoding"),
            Backups: directory.Combine("Backups"),
            Logs: directory.Combine("Logs"));

        foreach (var path in Paths.All)
        {
            Directory.CreateDirectory(path);
        }
    }

    public AppPaths Paths { get; }

    public string DatabasePath => Path.Combine(Paths.Data, SqliteDatabase.FileName);

    /// <param name="migrate">true ise bütün migration'lar uygulanır.</param>
    public static async Task<TestDatabase> CreateAsync(bool migrate = true)
    {
        var database = new TestDatabase(new TemporaryDirectory("mm-db-"));
        if (migrate)
        {
            await using var context = database.CreateContext();
            await context.Database.MigrateAsync();
        }

        return database;
    }

    /// <summary>
    /// Kullanıcıya bağlı tablolar (UserItemData, AuditLog...) için gerçek bir kullanıcı satırı ekler (İB 5.3'ten beri yabancı
    /// anahtar var). Parola ve rol yoktur; yalnızca veri bütünlüğü içindir.
    /// </summary>
    public async Task<Guid> CreateUserAsync(Guid? id = null, string? userName = null)
    {
        var user = new MediaManager.Infrastructure.Identity.ApplicationUser
        {
            UserName = userName ?? "u" + Guid.NewGuid().ToString("N"),
            DisplayName = "Test",
            CreatedAt = DateTime.UtcNow,
        };
        if (id is { } fixedId)
        {
            user.Id = fixedId;
        }

        user.NormalizedUserName = new MediaManager.Infrastructure.Identity.TurkishLookupNormalizer().NormalizeName(user.UserName);
        await using var context = CreateContext();
        context.Users.Add(user);
        await context.SaveChangesAsync();
        return user.Id;
    }

    public MediaDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<MediaDbContext>();
        SqliteDatabase.Configure(options, DatabasePath);
        return new MediaDbContext(options.Options);
    }

    public void Dispose() => _directory.Dispose();
}
