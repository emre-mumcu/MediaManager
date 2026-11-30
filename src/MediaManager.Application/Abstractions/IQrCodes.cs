namespace MediaManager.Application.Abstractions;

/// <summary>QR kodu üretimi (sunucuda, çevrimdışı; Architecture §5.3).</summary>
public interface IQrCodes
{
    /// <summary>
    /// Metni QR kodu olarak SVG işaretlemesine çevirir. Boyutu <c>viewBox</c> ile verilir; görüntü boyutu CSS ile ayarlanır.
    /// SVG yalnızca dikdörtgenlerden oluşur, betik veya dış kaynak içermez.
    /// </summary>
    string ToSvg(string text);
}
