using MediaManager.Domain.Common;

namespace MediaManager.Domain.Media;

/// <summary>
/// Videonun yanındaki harici altyazı dosyası (Database-Design §3.2, docs/Media-Naming.md). Yol, videonun kütüphane
/// klasörüne göreli tutulur; dil ISO 639-2/B kodudur (<c>Film.tr.srt</c> → <c>tur</c>).
/// </summary>
public sealed class ExternalSubtitle
{
    public const int MaxFormatLength = 10;
    public const int LanguageLength = 3;

    private ExternalSubtitle()
    {
        RelativePath = string.Empty;
        Format = string.Empty;
    }

    public ExternalSubtitle(
        Guid mediaFileId, string relativePath, string format, string? language, bool isForced, bool isDefault, bool isHearingImpaired,
        long sizeBytes, DateTime modifiedAtUtc)
    {
        if (string.IsNullOrWhiteSpace(format) || format.Length > MaxFormatLength)
        {
            throw new DomainException($"Altyazı biçimi 1–{MaxFormatLength} karakter olmalıdır.");
        }

        if (language is not null && language.Length != LanguageLength)
        {
            throw new DomainException("Altyazı dili üç harfli ISO 639-2 kodu olmalıdır.");
        }

        Id = Guid.CreateVersion7();
        MediaFileId = mediaFileId;
        RelativePath = MediaFile.ValidateRelativePath(relativePath);
        Format = format;
        Language = language;
        IsForced = isForced;
        IsDefault = isDefault;
        IsHearingImpaired = isHearingImpaired;
        SizeBytes = sizeBytes;
        ModifiedAt = modifiedAtUtc;
    }

    public Guid Id { get; private set; }

    public Guid MediaFileId { get; private set; }

    public string RelativePath { get; private set; }

    public string Format { get; private set; }

    public string? Language { get; private set; }

    public bool IsForced { get; private set; }

    public bool IsDefault { get; private set; }

    public bool IsHearingImpaired { get; private set; }

    public long SizeBytes { get; private set; }

    public DateTime ModifiedAt { get; private set; }

    /// <summary>Dosya değiştiyse bilgileri günceller.</summary>
    public void UpdateFileInfo(long sizeBytes, DateTime modifiedAtUtc)
    {
        SizeBytes = sizeBytes;
        ModifiedAt = modifiedAtUtc;
    }
}
