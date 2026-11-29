namespace MediaManager.Web.Hosting;

/// <summary>
/// <c>MediaManager:Storage</c> yapılandırma bölümü. Bütün değerler isteğe bağlıdır;
/// boş bırakılanlar veri kök dizini altındaki varsayılan alt dizinlere çözümlenir.
/// </summary>
internal sealed class StorageOptions
{
    internal const string SectionName = "MediaManager:Storage";

    /// <summary>
    /// Veri kök dizini. Yalnızca <c>appsettings.json</c>, ortam değişkenleri veya komut satırından okunur;
    /// <c>appsettings.Local.json</c> bu dizinin içinde bulunduğu için orada verilen değer dikkate alınmaz.
    /// </summary>
    public string? DataRoot { get; set; }

    public string? CacheDirectory { get; set; }

    public string? TranscodingDirectory { get; set; }

    public string? BackupDirectory { get; set; }
}
