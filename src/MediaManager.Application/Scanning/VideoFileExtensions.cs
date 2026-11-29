namespace MediaManager.Application.Scanning;

/// <summary>Tarayıcının video olarak kabul ettiği dosya uzantıları.</summary>
public static class VideoFileExtensions
{
    private static readonly HashSet<string> Extensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".mkv", ".mp4", ".m4v", ".avi", ".mov", ".wmv", ".webm", ".ts", ".m2ts", ".mts",
        ".mpg", ".mpeg", ".flv", ".3gp", ".ogv", ".vob",
    };

    public static bool IsVideo(string path) => Extensions.Contains(Path.GetExtension(path));
}
