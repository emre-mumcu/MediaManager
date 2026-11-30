using System.Collections.Frozen;
using System.Text.RegularExpressions;
using MediaManager.Domain.Media;

namespace MediaManager.Application.Scanning.Naming;

/// <summary>Ekstra: türü ve ait olduğu içeriğin klasörü (kütüphaneye göreli; kökteyse boş).</summary>
/// <param name="Type">Fragman, kamera arkası, silinmiş sahne veya diğer.</param>
/// <param name="OwnerFolder">Ekstranın ait olduğu film veya dizinin klasörü.</param>
/// <param name="Title">Ekstranın başlığı.</param>
public sealed record ParsedExtra(ExtraType Type, string OwnerFolder, string Title);

/// <summary>
/// Ekstra ve fragman tanıma (P0 §6, docs/Media-Naming.md):
/// <list type="bullet">
/// <item>Klasör: <c>Trailers</c>, <c>Featurettes</c>, <c>Behind The Scenes</c>, <c>Interviews</c>, <c>Deleted Scenes</c>, <c>Extras</c>,
/// <c>Scenes</c>, <c>Shorts</c>, <c>Other</c> (ve Türkçe karşılıkları). İçindeki her video, klasörün üstündeki içeriğe aittir.</item>
/// <item>Ek: <c>Film (2010)-trailer.mkv</c>, <c>-featurette</c>, <c>-behindthescenes</c>, <c>-deleted</c>, <c>-interview</c>, <c>-scene</c>,
/// <c>-short</c>, <c>-other</c>, <c>-extra</c>. Aynı klasördeki içeriğe aittir.</item>
/// </list>
/// </summary>
public static partial class ExtraNames
{
    private static readonly FrozenDictionary<string, ExtraType> Folders = new Dictionary<string, ExtraType>(StringComparer.OrdinalIgnoreCase)
    {
        ["trailers"] = ExtraType.Trailer, ["trailer"] = ExtraType.Trailer, ["fragmanlar"] = ExtraType.Trailer, ["fragman"] = ExtraType.Trailer,
        ["featurettes"] = ExtraType.BehindTheScenes, ["featurette"] = ExtraType.BehindTheScenes,
        ["behind the scenes"] = ExtraType.BehindTheScenes, ["behindthescenes"] = ExtraType.BehindTheScenes,
        ["making of"] = ExtraType.BehindTheScenes, ["interviews"] = ExtraType.BehindTheScenes, ["kamera arkası"] = ExtraType.BehindTheScenes,
        ["deleted scenes"] = ExtraType.Deleted, ["deletedscenes"] = ExtraType.Deleted, ["deleted"] = ExtraType.Deleted,
        ["silinen sahneler"] = ExtraType.Deleted,
        ["extras"] = ExtraType.Other, ["extra"] = ExtraType.Other, ["scenes"] = ExtraType.Other, ["shorts"] = ExtraType.Other,
        ["other"] = ExtraType.Other, ["bonus"] = ExtraType.Other, ["ekstralar"] = ExtraType.Other,
    }.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);

    private static readonly FrozenDictionary<string, ExtraType> Suffixes = new Dictionary<string, ExtraType>(StringComparer.OrdinalIgnoreCase)
    {
        ["trailer"] = ExtraType.Trailer,
        ["featurette"] = ExtraType.BehindTheScenes, ["behindthescenes"] = ExtraType.BehindTheScenes, ["interview"] = ExtraType.BehindTheScenes,
        ["deleted"] = ExtraType.Deleted, ["deletedscene"] = ExtraType.Deleted,
        ["scene"] = ExtraType.Other, ["short"] = ExtraType.Other, ["other"] = ExtraType.Other, ["extra"] = ExtraType.Other,
    }.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);

    /// <returns>Ekstra değilse <see langword="null"/>.</returns>
    public static ParsedExtra? Detect(string relativePath)
    {
        var segments = relativePath.Split(['\\', '/'], StringSplitOptions.RemoveEmptyEntries);
        var fileName = Path.GetFileNameWithoutExtension(segments[^1]);

        // En içteki ekstra klasörü belirleyicidir (Film\Extras\Trailers\x.mkv → fragman).
        for (var i = segments.Length - 2; i >= 0; i--)
        {
            if (Folders.TryGetValue(segments[i], out var type))
            {
                var owner = string.Join(Path.DirectorySeparatorChar, segments[..i].TakeWhile(segment => !Folders.ContainsKey(segment)));
                return new ParsedExtra(type, owner, NameText.Clean(fileName));
            }
        }

        var match = Suffix().Match(fileName);
        if (match.Success && Suffixes.TryGetValue(match.Groups["type"].Value, out var suffixType))
        {
            var title = NameText.Clean(fileName[..match.Index]);
            return new ParsedExtra(suffixType, string.Join(Path.DirectorySeparatorChar, segments[..^1]), title.Length > 0 ? title : NameText.Clean(fileName));
        }

        return null;
    }

    [GeneratedRegex(@"[-._](?<type>[a-z]+)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Suffix();
}
