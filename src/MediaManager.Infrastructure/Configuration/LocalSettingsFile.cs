using System.Text.Json;
using System.Text.Json.Nodes;

namespace MediaManager.Infrastructure.Configuration;

/// <summary>
/// Veri dizinindeki <c>appsettings.Local.json</c> (P0 §14): kurulumdan sonra makineye özgü ayarlar. Yazma atomiktir
/// (geçici dosya + yer değiştirme); dosyadaki diğer ayarlar korunur. Secret yazılmaz (CLAUDE.md §4).
/// </summary>
public static class LocalSettingsFile
{
    public const string FileName = "appsettings.Local.json";

    private static readonly JsonSerializerOptions WriteOptions = new() { WriteIndented = true };

    /// <summary>
    /// <paramref name="key"/> (iki nokta ayraçlı, ör. <c>MediaManager:FFmpeg:Directory</c>) değerini yazar;
    /// <paramref name="value"/> <see langword="null"/> ise anahtarı kaldırır.
    /// </summary>
    public static async Task SetAsync(string filePath, string key, string? value, CancellationToken cancellationToken)
    {
        var root = await ReadAsync(filePath, cancellationToken);
        var segments = key.Split(':', StringSplitOptions.RemoveEmptyEntries);
        var node = root;
        foreach (var segment in segments[..^1])
        {
            if (node[segment] is not JsonObject child)
            {
                child = [];
                node[segment] = child;
            }

            node = child;
        }

        if (value is null)
        {
            node.Remove(segments[^1]);
        }
        else
        {
            node[segments[^1]] = value;
        }

        var temporary = filePath + ".tmp";
        await File.WriteAllTextAsync(temporary, root.ToJsonString(WriteOptions), cancellationToken);
        File.Move(temporary, filePath, overwrite: true);
    }

    private static async Task<JsonObject> ReadAsync(string filePath, CancellationToken cancellationToken)
    {
        if (!File.Exists(filePath))
        {
            return [];
        }

        var text = await File.ReadAllTextAsync(filePath, cancellationToken);
        return string.IsNullOrWhiteSpace(text)
            ? []
            : JsonNode.Parse(text, documentOptions: new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip }) as JsonObject ?? [];
    }
}
