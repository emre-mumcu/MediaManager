using Microsoft.Data.Sqlite;

namespace MediaManager.Testing;

/// <summary>Test başına benzersiz geçici dizin; atılırken içeriğiyle birlikte silinir.</summary>
public sealed class TemporaryDirectory : IDisposable
{
    public TemporaryDirectory(string prefix = "mm-test-")
    {
        Path = Directory.CreateTempSubdirectory(prefix).FullName;
    }

    public string Path { get; }

    public string Combine(params string[] parts) => System.IO.Path.Combine([Path, .. parts]);

    public void Dispose()
    {
        // Havuzdaki SQLite bağlantıları veritabanı dosyalarını kilitli tutar.
        SqliteConnection.ClearAllPools();

        if (Directory.Exists(Path))
        {
            Directory.Delete(Path, recursive: true);
        }
    }
}
