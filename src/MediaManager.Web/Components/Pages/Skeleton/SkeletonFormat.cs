using System.Globalization;
using MediaManager.Domain.Libraries;
using MediaManager.Domain.Media;
using MediaManager.Domain.Operations;

namespace MediaManager.Web.Components.Pages.Skeleton;

/// <summary>
/// Phase 3 iskelet sayfaları için biçimlendirme ve sabit Türkçe metinler (ADR-0027, geçici istisna).
/// İB 4.4/4.6'da yerelleştirilmiş bileşenlerle değiştirilecek.
/// </summary>
internal static class SkeletonFormat
{
    public static string Size(long bytes) => bytes switch
    {
        >= 1L << 30 => (bytes / (double)(1L << 30)).ToString("0.0", CultureInfo.CurrentCulture) + " GB",
        >= 1L << 20 => (bytes / (double)(1L << 20)).ToString("0.0", CultureInfo.CurrentCulture) + " MB",
        _ => (bytes / 1024.0).ToString("0", CultureInfo.CurrentCulture) + " KB",
    };

    public static string Duration(TimeSpan? duration) => duration is { } value
        ? value.TotalHours >= 1 ? value.ToString(@"h\:mm\:ss", CultureInfo.InvariantCulture) : value.ToString(@"m\:ss", CultureInfo.InvariantCulture)
        : "—";

    public static string Date(DateTime? utc) =>
        utc is { } value ? value.ToLocalTime().ToString("g", CultureInfo.CurrentCulture) : "—";

    public static string Kind(LibraryKind kind) => kind switch
    {
        LibraryKind.Movies => "Filmler",
        LibraryKind.Videos => "Videolar",
        LibraryKind.TvShows => "Diziler",
        LibraryKind.Photos => "Fotoğraflar",
        _ => kind.ToString(),
    };

    public static string Kind(MediaItemKind kind) => kind switch
    {
        MediaItemKind.Movie => "Film",
        MediaItemKind.Video => "Video",
        _ => kind.ToString(),
    };

    public static (string Text, string Css) Status(SourceStatus status) => status switch
    {
        SourceStatus.Online => ("Çevrimiçi", "text-bg-success"),
        SourceStatus.Offline => ("Çevrimdışı", "text-bg-secondary"),
        SourceStatus.AccessDenied => ("Erişim yok", "text-bg-danger"),
        _ => ("Bilinmiyor", "text-bg-light"),
    };

    public static string Job(JobKind kind) => kind switch
    {
        JobKind.LibraryScan => "Tarama",
        JobKind.ProbeBatch => "Analiz",
        JobKind.ArtworkBatch => "Kapak üretimi",
        _ => kind.ToString(),
    };

    public static (string Text, string Css) Job(JobStatus status) => status switch
    {
        JobStatus.Queued => ("Sırada", "text-bg-secondary"),
        JobStatus.Running => ("Çalışıyor", "text-bg-primary"),
        JobStatus.Succeeded => ("Tamamlandı", "text-bg-success"),
        JobStatus.Failed => ("Başarısız", "text-bg-danger"),
        JobStatus.Cancelled => ("İptal edildi", "text-bg-secondary"),
        JobStatus.Interrupted => ("Kesildi", "text-bg-warning"),
        _ => (status.ToString(), "text-bg-light"),
    };

    public static string Stream(MediaStreamType type) => type switch
    {
        MediaStreamType.Video => "Video",
        MediaStreamType.Audio => "Ses",
        MediaStreamType.Subtitle => "Altyazı",
        MediaStreamType.Attachment => "Ek",
        _ => type.ToString(),
    };
}
