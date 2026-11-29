using MediaManager.Application.Media;
using MediaManager.Domain.Media;

namespace MediaManager.Web.Components.Pages.Items;

/// <summary>
/// Teknik kalite etiketleri (çözünürlük, ses kanal düzeni). "4K", "1080p", "5.1" gibi etiketler evrensel teknik
/// kısaltmalardır ve çevrilmez; "Stereo" ve "{n} kanal" kaynak dosyasından gelir.
/// </summary>
internal static class MediaBadges
{
    /// <summary>Video akışının yüksekliğine göre çözünürlük etiketi; video yoksa <see langword="null"/>.</summary>
    public static string? Resolution(StreamDetails? video) => video?.Height switch
    {
        null => null,
        >= 2000 => "4K",
        >= 1400 => "1440p",
        >= 1000 => "1080p",
        >= 700 => "720p",
        _ => "SD",
    };

    /// <summary>Çok kanallı sesin yaygın adı ("5.1", "7.1"); stereo ve diğerleri için <see langword="null"/>.</summary>
    public static string? SurroundLayout(int? channels) => channels switch
    {
        6 => "5.1",
        8 => "7.1",
        _ => null,
    };

    public static StreamDetails? PrimaryVideo(FileDetails file) =>
        file.Streams.FirstOrDefault(stream => stream is { Type: MediaStreamType.Video, IsDefault: true })
        ?? file.Streams.FirstOrDefault(stream => stream.Type == MediaStreamType.Video);

    public static StreamDetails? PrimaryAudio(FileDetails file) =>
        file.Streams.FirstOrDefault(stream => stream is { Type: MediaStreamType.Audio, IsDefault: true })
        ?? file.Streams.FirstOrDefault(stream => stream.Type == MediaStreamType.Audio);
}
