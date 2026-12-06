namespace MediaManager.Domain.Photos;

/// <summary>Çekim tarihinin kaynağı (Database-Design §3.3).</summary>
public enum TakenAtSource
{
    Exif = 1,
    FileCreated = 2,
    FileModified = 3,
}

/// <summary>Fotoğraf dosyasından okunan bilgiler (EXIF ve görüntü başlığı). Boyutlar yön düzeltmesi sonrasıdır.</summary>
public sealed record PhotoInfo(
    int Width,
    int Height,
    int Orientation,
    DateTime? TakenAtLocal,
    TakenAtSource TakenAtSource,
    string? CameraMake = null,
    string? CameraModel = null,
    string? LensModel = null,
    double? FocalLengthMm = null,
    double? Aperture = null,
    string? ExposureTime = null,
    int? Iso = null,
    double? Latitude = null,
    double? Longitude = null);

/// <summary>
/// Fotoğrafa özel bilgiler (1:1, yalnızca <see cref="Media.Photo"/>; ADR-0011, ADR-0020). GPS saklanır ama harita gösterilmez (P0 §6A).
/// </summary>
public sealed class PhotoMetadata
{
    public const int MaxTextLength = 100;
    public const int MaxFormatLength = 10;

    private PhotoMetadata()
    {
        Format = string.Empty;
    }

    public PhotoMetadata(Guid mediaItemId, string format, bool isSupported)
    {
        MediaItemId = mediaItemId;
        Format = Limit(format, MaxFormatLength)!;
        IsSupported = isSupported;
    }

    public Guid MediaItemId { get; private set; }

    public int Width { get; private set; }

    public int Height { get; private set; }

    /// <summary>EXIF yönü 1–8 (1 = normal).</summary>
    public int Orientation { get; private set; } = 1;

    /// <summary>Çekim zamanı (yerel saat, saat dilimsiz; ADR-0010).</summary>
    public DateTime? TakenAtLocal { get; private set; }

    public TakenAtSource TakenAtSource { get; private set; } = TakenAtSource.FileModified;

    public string? CameraMake { get; private set; }

    public string? CameraModel { get; private set; }

    public string? LensModel { get; private set; }

    public double? FocalLengthMm { get; private set; }

    public double? Aperture { get; private set; }

    public string? ExposureTime { get; private set; }

    public int? Iso { get; private set; }

    public double? Latitude { get; private set; }

    public double? Longitude { get; private set; }

    /// <summary>Dosya biçimi: jpeg, png, webp, gif; desteklenmeyenler heic, raw … (P0 §6A).</summary>
    public string Format { get; private set; }

    /// <summary>Önizleme üretilebilir mi? HEIC ve RAW desteklenmez; listelenir ama görseli yoktur.</summary>
    public bool IsSupported { get; private set; }

    public void Update(PhotoInfo info)
    {
        Width = Math.Max(0, info.Width);
        Height = Math.Max(0, info.Height);
        Orientation = info.Orientation is >= 1 and <= 8 ? info.Orientation : 1;
        TakenAtLocal = info.TakenAtLocal;
        TakenAtSource = info.TakenAtSource;
        CameraMake = Limit(info.CameraMake, MaxTextLength);
        CameraModel = Limit(info.CameraModel, MaxTextLength);
        LensModel = Limit(info.LensModel, MaxTextLength);
        FocalLengthMm = Finite(info.FocalLengthMm);
        Aperture = Finite(info.Aperture);
        ExposureTime = Limit(info.ExposureTime, MaxTextLength);
        Iso = info.Iso is > 0 ? info.Iso : null;
        Latitude = info.Latitude is >= -90 and <= 90 ? info.Latitude : null;
        Longitude = info.Longitude is >= -180 and <= 180 ? info.Longitude : null;
    }

    public void SetFormat(string format, bool isSupported)
    {
        Format = Limit(format, MaxFormatLength)!;
        IsSupported = isSupported;
    }

    private static double? Finite(double? value) => value is { } number && double.IsFinite(number) && number > 0 ? number : null;

    private static string? Limit(string? value, int max)
    {
        var trimmed = value?.Trim().TrimEnd('\0');
        return string.IsNullOrEmpty(trimmed) ? null : trimmed.Length > max ? trimmed[..max] : trimmed;
    }
}
