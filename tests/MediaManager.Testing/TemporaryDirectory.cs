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

    private const int DeleteAttempts = 5;

    public void Dispose()
    {
        // Havuzdaki SQLite bağlantıları veritabanı dosyalarını kilitli tutar.
        SqliteConnection.ClearAllPools();

        // Virüs tarayıcısı gibi süreçler dosyaları kısa süre açık tutabilir; birkaç kez denenir.
        // Temizlik başarısızlığı testi başarısız kılmaz (dizin sistemin geçici klasöründedir).
        for (var attempt = 1; attempt <= DeleteAttempts && Directory.Exists(Path); attempt++)
        {
            try
            {
                Directory.Delete(Path, recursive: true);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                Thread.Sleep(100 * attempt);
            }
        }
    }
}
