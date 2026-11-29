namespace MediaManager.Web.Hosting;

/// <summary><c>MediaManager:Network</c> yapılandırma bölümü (ADR-0005).</summary>
internal sealed class NetworkOptions
{
    internal const string SectionName = "MediaManager:Network";

    /// <summary>
    /// Sabitlenmiş port. Boşsa 11977'den başlayarak boş port aranır.
    /// Sabitlenmişse ve doluysa uygulama başka porta geçmez, hata verir (yer imleri bozulmasın diye).
    /// </summary>
    public int? Port { get; set; }
}
