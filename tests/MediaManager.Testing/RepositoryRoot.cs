namespace MediaManager.Testing;

/// <summary>Testlerin depo içindeki dosyalara (lock dosyaları, TestVideo) erişmesi için depo kökü.</summary>
public static class RepositoryRoot
{
    private static readonly Lazy<string> Root = new(() =>
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(System.IO.Path.Combine(directory.FullName, "MediaManager.slnx")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName
            ?? throw new InvalidOperationException("MediaManager.slnx bulunamadı; testler depo içinden çalıştırılmalı.");
    });

    public static string Path => Root.Value;

    /// <summary>
    /// Kişisel test medyası klasörü (CLAUDE.md §7): git dışıdır, içeriği değiştirilmez,
    /// otomatik testler ona bağımlı olamaz.
    /// </summary>
    public static string TestVideoDirectory => System.IO.Path.Combine(Root.Value, "TestVideo");
}
