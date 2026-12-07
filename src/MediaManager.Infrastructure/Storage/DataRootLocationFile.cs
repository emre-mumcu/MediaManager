using System.Text.Json;
using System.Text.Json.Serialization;

namespace MediaManager.Infrastructure.Storage;

/// <summary>
/// Varsayılan veri kökündeki <c>location.json</c> (ADR-0037): seçilen veri kökü ve daha önce seçilen kökler. Veritabanı seçilen kökün
/// içinde olduğu için bu dosya onun dışında, her zaman varsayılan kökte durur. Yalnızca mutlak ve yerel yollar okunur; bozuk veya
/// okunamayan dosya yok sayılır (varsayılan kök kullanılır). Yazma atomiktir (geçici dosya + yer değiştirme).
/// </summary>
public static class DataRootLocationFile
{
    public const string FileName = "location.json";

    /// <summary>Saklanan geçmiş kök sayısı.</summary>
    internal const int MaxHistory = 10;

    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        ReadCommentHandling = JsonCommentHandling.Skip,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    /// <summary>Dosyanın içeriği.</summary>
    /// <param name="Selected">Seçilen kök; <c>null</c> ise varsayılan kök kullanılır.</param>
    /// <param name="History">Daha önce seçilen kökler, en yeniden eskiye.</param>
    public sealed record Document(string? Selected, IReadOnlyList<string> History)
    {
        public static readonly Document Empty = new(null, []);
    }

    public static Document Read(string filePath)
    {
        try
        {
            if (!File.Exists(filePath))
            {
                return Document.Empty;
            }

            var stored = JsonSerializer.Deserialize<Stored>(File.ReadAllText(filePath), Options);
            return new Document(
                IsUsable(stored?.Selected) ? stored!.Selected : null,
                (stored?.History ?? []).Where(path => IsUsable(path)).ToList());
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
        {
            return Document.Empty;
        }
    }

    /// <summary>
    /// <paramref name="root"/> kökünü seçer ve geçmişin başına ekler. Varsayılan kök seçilirse seçim kaldırılır (varsayılana dönülür).
    /// </summary>
    public static void Select(string filePath, string root, string defaultRoot)
    {
        var current = Read(filePath);
        var history = current.History
            .Where(path => !string.Equals(path, root, StringComparison.OrdinalIgnoreCase))
            .Prepend(root)
            .Take(MaxHistory)
            .ToList();
        var selected = string.Equals(root, defaultRoot, StringComparison.OrdinalIgnoreCase) ? null : root;

        Directory.CreateDirectory(Path.GetDirectoryName(filePath)!);
        var temporary = filePath + ".tmp";
        File.WriteAllText(temporary, JsonSerializer.Serialize(new Stored { Selected = selected, History = history }, Options));
        File.Move(temporary, filePath, overwrite: true);
    }

    private static bool IsUsable(string? path) =>
        !string.IsNullOrWhiteSpace(path) && Path.IsPathFullyQualified(path) && !path.StartsWith(@"\\", StringComparison.Ordinal);

    private sealed class Stored
    {
        public string? Selected { get; set; }

        public List<string>? History { get; set; }
    }
}
