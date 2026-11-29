using System.Text.RegularExpressions;

namespace MediaManager.Infrastructure.FFmpeg;

/// <summary><c>ffmpeg -version</c> çıktısının ilk satırını çözümler.</summary>
internal static partial class FfmpegVersion
{
    /// <summary>Desteklenen en düşük FFmpeg sürümü (HLS fMP4 ve kullanılan filtreler için).</summary>
    internal static readonly Version Minimum = new(7, 0);

    /// <summary>
    /// Örnekler: <c>ffmpeg version 9.0.2-full_build-www.gyan.dev Copyright…</c> → (9.0.2-full_build-www.gyan.dev, 9.0.2);
    /// <c>ffmpeg version n7.1-…</c> → 7.1; <c>ffmpeg version N-118000-g…</c> (git derlemesi) → sayısal sürüm yok.
    /// </summary>
    public static (string? Text, Version? Number) Parse(string versionOutput)
    {
        var match = VersionLine().Match(versionOutput);
        if (!match.Success)
        {
            return (null, null);
        }

        var text = match.Groups["text"].Value;
        var numeric = NumericPrefix().Match(text);
        return numeric.Success && Version.TryParse(numeric.Groups["number"].Value, out var number)
            ? (text, number)
            : (text, null);
    }

    [GeneratedRegex(@"^ffmpeg version (?<text>\S+)", RegexOptions.Multiline | RegexOptions.CultureInvariant)]
    private static partial Regex VersionLine();

    [GeneratedRegex(@"^n?(?<number>\d+\.\d+(\.\d+)?)", RegexOptions.CultureInvariant)]
    private static partial Regex NumericPrefix();
}
