namespace MediaManager.Application.Scanning;

/// <summary>Photos kütüphanesinde fotoğraf olarak kabul edilen dosyalar (P0 §6A).</summary>
public static class PhotoFileExtensions
{
    /// <summary>Önizlemesi üretilebilen biçimler: uzantı → biçim adı.</summary>
    private static readonly Dictionary<string, string> Supported = new(StringComparer.OrdinalIgnoreCase)
    {
        [".jpg"] = "jpeg",
        [".jpeg"] = "jpeg",
        [".jpe"] = "jpeg",
        [".png"] = "png",
        [".webp"] = "webp",
        [".gif"] = "gif",
    };

    /// <summary>Listelenen ama v1'de işlenmeyen biçimler (HEIC/HEIF ve RAW; Windows'ta ek codec gerektirir).</summary>
    private static readonly Dictionary<string, string> Unsupported = new(StringComparer.OrdinalIgnoreCase)
    {
        [".heic"] = "heic",
        [".heif"] = "heif",
        [".avif"] = "avif",
        [".dng"] = "raw",
        [".cr2"] = "raw",
        [".cr3"] = "raw",
        [".nef"] = "raw",
        [".arw"] = "raw",
        [".orf"] = "raw",
        [".rw2"] = "raw",
        [".raf"] = "raw",
        [".srw"] = "raw",
        [".pef"] = "raw",
    };

    public static bool IsPhoto(string path)
    {
        var extension = Path.GetExtension(path);
        return Supported.ContainsKey(extension) || Unsupported.ContainsKey(extension);
    }

    /// <summary>Biçim adı ve desteklenip desteklenmediği; fotoğraf değilse <see langword="null"/>.</summary>
    public static (string Format, bool IsSupported)? Describe(string path)
    {
        var extension = Path.GetExtension(path);
        if (Supported.TryGetValue(extension, out var format))
        {
            return (format, true);
        }

        return Unsupported.TryGetValue(extension, out format) ? (format, false) : null;
    }
}
