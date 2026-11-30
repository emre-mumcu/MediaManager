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

    /// <summary>
    /// Yerel ağdaki cihazlara açık mı (bütün arayüzlerde dinleme). Boşsa: üretimde açık, Development ortamında kapalı
    /// (kullanıcı kararı, 2026-11-30; geliştirme makinesinde güvenlik duvarı penceresi çıkmasın diye).
    /// </summary>
    public bool? ListenOnLocalNetwork { get; set; }
}
