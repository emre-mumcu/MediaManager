using MediaManager.Domain.Common;

namespace MediaManager.Domain.Media;

/// <summary>Dosyanın diskteki durumu. Değerler veritabanında saklandığı için değiştirilmez.</summary>
public enum MediaFileState
{
    Present = 1,
    Missing = 2,
    Unreadable = 3,
}

/// <summary>
/// Bir medya öğesine ait fiziksel dosya. Yol, kütüphane klasörüne <b>göreli</b> tutulur; mutlak yol veya
/// üst dizine çıkan (<c>..</c>) bölüm kabul edilmez (Risks.md S3, ilk savunma hattı).
/// </summary>
public sealed class MediaFile
{
    public const int MaxRelativePathLength = 1024;
    public const int MaxFingerprintLength = 32;
    public const int MaxVersionLabelLength = 50;

    private readonly List<MediaStream> _streams = [];
    /// <summary>Kaydedilen en fazla bölüm işareti; bozuk dosyalar binlerce işaret bildirebilir.</summary>
    public const int MaxChapters = 500;

    private readonly List<Chapter> _chapters = [];

    private MediaFile()
    {
        RelativePath = string.Empty;
    }

    internal MediaFile(Guid mediaItemId, Guid libraryFolderId, string relativePath, long sizeBytes, DateTime modifiedAtUtc)
    {
        Id = Guid.CreateVersion7();
        MediaItemId = mediaItemId;
        LibraryFolderId = libraryFolderId;
        RelativePath = ValidateRelativePath(relativePath);
        State = MediaFileState.Present;
        SetFileInfo(sizeBytes, modifiedAtUtc);
    }

    public Guid Id { get; private set; }

    public Guid MediaItemId { get; private set; }

    public Guid LibraryFolderId { get; private set; }

    /// <summary>Klasöre göreli yol; ayraç olarak <c>\</c> kullanılır.</summary>
    public string RelativePath { get; private set; }

    public long SizeBytes { get; private set; }

    /// <summary>Dosya sistemindeki son değiştirilme zamanı (UTC).</summary>
    public DateTime ModifiedAt { get; private set; }

    public MediaFileState State { get; private set; }

    public DateTime? MissingSince { get; private set; }

    /// <summary>Taşınan dosya tespiti için parmak izi: boyut + XxHash64 (ilk ve son 1 MB) (ADR-0018).</summary>
    public string? Fingerprint { get; private set; }

    /// <summary>Aynı filmin sürümü (<c>4K</c>, <c>Director's Cut</c>); dosya adından.</summary>
    public string? VersionLabel { get; private set; }

    /// <summary>Çok parçalı dosyanın parça numarası (<c>cd1</c> → 1).</summary>
    public int? PartNumber { get; private set; }

    /// <summary>FFprobe <c>format_name</c> değeri (ör. <c>mov,mp4,m4a,3gp,3g2,mj2</c>).</summary>
    public string? Container { get; private set; }

    public long? DurationTicks { get; private set; }

    /// <summary>Toplam bit hızı (bit/sn).</summary>
    public long? Bitrate { get; private set; }

    /// <summary>Boşsa dosya henüz analiz edilmemiştir (probe kuyruğu, ADR-0016).</summary>
    public DateTime? ProbedAt { get; private set; }

    public string? ProbeError { get; private set; }

    public IReadOnlyCollection<MediaStream> Streams => _streams;

    /// <summary>Bölüm işaretleri, başlangıca göre sıralı (İB 7.1).</summary>
    public IReadOnlyCollection<Chapter> Chapters => _chapters;

    /// <summary>Boyut veya değiştirilme zamanı farklıysa bilgileri günceller ve yeniden analiz gerektirir.</summary>
    /// <returns>Dosya değiştiyse <c>true</c>.</returns>
    public bool UpdateFileInfo(long sizeBytes, DateTime modifiedAtUtc)
    {
        if (sizeBytes == SizeBytes && modifiedAtUtc == ModifiedAt)
        {
            return false;
        }

        SetFileInfo(sizeBytes, modifiedAtUtc);
        ProbedAt = null;
        ProbeError = null;
        return true;
    }

    public void SetFingerprint(string fingerprint)
    {
        if (string.IsNullOrWhiteSpace(fingerprint) || fingerprint.Length > MaxFingerprintLength)
        {
            throw new DomainException($"Parmak izi 1–{MaxFingerprintLength} karakter olmalıdır.");
        }

        Fingerprint = fingerprint;
    }

    /// <summary>Sürüm etiketi ve parça numarası (dosya adından; ikisi de isteğe bağlı).</summary>
    public void SetVersion(string? versionLabel, int? partNumber)
    {
        if (versionLabel is { Length: > MaxVersionLabelLength } || partNumber is < 1)
        {
            throw new DomainException("Geçersiz sürüm etiketi veya parça numarası.");
        }

        VersionLabel = versionLabel;
        PartNumber = partNumber;
    }

    /// <summary>
    /// Dosya diskte bulunamadı (Database-Design §4): kayıt silinmez, <see cref="MediaFileState.Missing"/> olur. Geri gelirse
    /// veya taşındığı bulunursa kullanıcı verisi korunur. İlk kaybolma zamanı korunur.
    /// </summary>
    public void MarkMissing(DateTime nowUtc)
    {
        if (State != MediaFileState.Missing)
        {
            State = MediaFileState.Missing;
            MissingSince = nowUtc;
        }
    }

    /// <summary>Kayıp dosya aynı yerde yeniden bulundu.</summary>
    public void MarkPresent()
    {
        State = MediaFileState.Present;
        MissingSince = null;
    }

    /// <summary>
    /// Dosya taşındı veya yeniden adlandırıldı (parmak izi eşleşmesi, ADR-0018): kayıt yeni konuma bağlanır, öğe ve kullanıcı
    /// verisi korunur. İçerik aynı olduğu için analiz sonuçları geçerli kalır.
    /// </summary>
    public void Relocate(Guid libraryFolderId, string relativePath, long sizeBytes, DateTime modifiedAtUtc)
    {
        LibraryFolderId = libraryFolderId;
        RelativePath = ValidateRelativePath(relativePath);
        SetFileInfo(sizeBytes, modifiedAtUtc);
        MarkPresent();
    }

    /// <summary>Başarılı FFprobe analizinin sonucunu kaydeder; önceki akışların ve bölüm işaretlerinin yerini alır.</summary>
    public void RecordProbe(
        string? container, TimeSpan? duration, long? bitrate, IEnumerable<MediaStream> streams, DateTime nowUtc, EmbeddedMetadata? embedded = null,
        IEnumerable<Chapter>? chapters = null)
    {
        var list = streams.ToList();
        if (list.GroupBy(stream => stream.StreamIndex).Any(group => group.Count() > 1))
        {
            throw new DomainException("Aynı akış indeksi birden fazla kez verilemez.");
        }

        Container = container;
        DurationTicks = duration?.Ticks;
        Bitrate = bitrate;
        _streams.Clear();
        _streams.AddRange(list);
        _chapters.Clear();
        _chapters.AddRange((chapters ?? []).OrderBy(chapter => chapter.StartTicks).Take(MaxChapters));
        EmbeddedTitle = Limit(embedded?.Title, MaxEmbeddedTextLength);
        EmbeddedYear = embedded?.Year is >= 1880 and <= 2200 ? embedded.Year : null;
        EmbeddedGenres = Limit(embedded?.Genres, MaxEmbeddedTextLength);
        EmbeddedOverview = Limit(embedded?.Overview, MediaItem.MaxOverviewLength);
        ProbedAt = nowUtc;
        ProbeError = null;
    }

    /// <summary>Fotoğraf işlendi (EXIF okundu, küçük görsel üretildi; İB 8.1). Video analiziyle aynı alan kullanılır.</summary>
    public void MarkImageProcessed(DateTime nowUtc)
    {
        ProbedAt = nowUtc;
        ProbeError = null;
    }

    /// <summary>Analiz başarısız oldu (bozuk dosya vb.). Yeniden denenmemesi için zaman damgası yazılır.</summary>
    public void RecordProbeFailure(string error, DateTime nowUtc)
    {
        ProbeError = error.Length <= MaxProbeErrorLength ? error : error[..MaxProbeErrorLength];
        ProbedAt = nowUtc;
    }

    public const int MaxProbeErrorLength = 1000;

    /// <summary>Gömülü başlık ve tür metninin en fazla uzunluğu.</summary>
    public const int MaxEmbeddedTextLength = 500;

    /// <summary>Gömülü başlık etiketi (ADR-0033: yalnızca "temiz" ise kullanılır).</summary>
    public string? EmbeddedTitle { get; private set; }

    /// <summary>Gömülü tarih etiketinden yıl.</summary>
    public int? EmbeddedYear { get; private set; }

    /// <summary>Gömülü tür etiketi (ham metin; birleştirmede ayrıştırılır).</summary>
    public string? EmbeddedGenres { get; private set; }

    /// <summary>Gömülü açıklama etiketi (<c>description</c>, <c>synopsis</c>, <c>comment</c>).</summary>
    public string? EmbeddedOverview { get; private set; }

    private static string? Limit(string? value, int maxLength) =>
        value?.Trim() is { Length: > 0 } trimmed ? trimmed.Length > maxLength ? trimmed[..maxLength] : trimmed : null;

    public static string ValidateRelativePath(string relativePath)
    {
        if (string.IsNullOrWhiteSpace(relativePath) || relativePath.Length > MaxRelativePathLength)
        {
            throw new DomainException($"Göreli dosya yolu 1–{MaxRelativePathLength} karakter olmalıdır.");
        }

        var normalized = relativePath.Replace('/', '\\');
        if (Path.IsPathRooted(normalized) || normalized.Contains(':', StringComparison.Ordinal))
        {
            throw new DomainException($"Dosya yolu klasöre göreli olmalıdır: '{relativePath}'");
        }

        if (normalized.Split('\\').Any(segment => segment is "" or "." or ".."))
        {
            throw new DomainException($"Dosya yolunda boş, '.' veya '..' bölümü olamaz: '{relativePath}'");
        }

        return normalized;
    }

    private void SetFileInfo(long sizeBytes, DateTime modifiedAtUtc)
    {
        if (sizeBytes < 0)
        {
            throw new DomainException("Dosya boyutu negatif olamaz.");
        }

        SizeBytes = sizeBytes;
        ModifiedAt = modifiedAtUtc;
    }
}

/// <summary>Video dosyasının gömülü metadata etiketleri (FFprobe <c>format.tags</c>; P0 §6 kaynak 3).</summary>
public sealed record EmbeddedMetadata(string? Title, int? Year, string? Genres, string? Overview);
