using MediaManager.Domain.Media;

namespace MediaManager.Application.Metadata;

/// <summary>Metadata için öğenin "ana" dosyası; tarayıcı (NFO değişikliği tespiti) ve birleştirme aynı dosyayı kullanır.</summary>
public static class MetadataFiles
{
    /// <summary>Mevcut dosyalardan etiketsiz sürüm ve ilk parça önce, sonra yol sırası.</summary>
    public static MediaFile? Primary(IEnumerable<MediaFile> files) =>
        files
            .Where(file => file.State == MediaFileState.Present)
            .OrderBy(file => file.VersionLabel is not null)
            .ThenBy(file => file.PartNumber ?? 0)
            .ThenBy(file => file.RelativePath, StringComparer.OrdinalIgnoreCase)
            .FirstOrDefault();
}
