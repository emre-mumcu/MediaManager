using MediaManager.Application.Abstractions;
using QRCoder;

namespace MediaManager.Infrastructure.Identity;

/// <summary>QRCoder ile SVG QR kodu (Architecture §5.3). Siyah-beyaz, sessiz bölgeli, boyut viewBox ile.</summary>
internal sealed class QrCodes : IQrCodes
{
    private const int PixelsPerModule = 4;

    public string ToSvg(string text)
    {
        using var generator = new QRCodeGenerator();
        using var data = generator.CreateQrCode(text, QRCodeGenerator.ECCLevel.M);
        return new SvgQRCode(data).GetGraphic(PixelsPerModule, "#000000", "#ffffff", true, SvgQRCode.SizingMode.ViewBoxAttribute);
    }
}
