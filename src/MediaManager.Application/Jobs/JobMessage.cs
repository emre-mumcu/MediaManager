using System.Globalization;

namespace MediaManager.Application.Jobs;

/// <summary>İş ilerleme mesajının türü. Arayüz her türü kendi dilinde biçimler (ADR-0031).</summary>
public enum JobMessageKind
{
    /// <summary>Argümanlar: taranan dosya, yeni dosya.</summary>
    ScanProgress,

    /// <summary>Argümanlar: analiz edilen, toplam.</summary>
    ProbeProgress,

    /// <summary>Argüman: kapağı üretilen öğe sayısı.</summary>
    ArtworkCompleted,

    /// <summary>Argümanlar: silinen kayıp dosya, silinen öğe.</summary>
    MissingFilesRemoved,
}

/// <summary>
/// Dile bağımsız iş ilerleme mesajı: tür + tamsayı argümanlar. <c>BackgroundJob.ProgressText</c> sütununda
/// <c>Tür;1;2</c> biçiminde saklanır (ADR-0031); metin veritabanına yazılmaz.
/// </summary>
public sealed record JobMessage(JobMessageKind Kind, IReadOnlyList<int> Arguments)
{
    private const char Separator = ';';

    public static JobMessage Of(JobMessageKind kind, params int[] arguments) => new(kind, arguments);

    /// <summary>Saklama biçimi: <c>ScanProgress;120;4</c>.</summary>
    public string Format() =>
        string.Join(Separator, Arguments.Select(argument => argument.ToString(CultureInfo.InvariantCulture)).Prepend(Kind.ToString()));

    /// <summary>Saklanan değeri çözer; bilinmeyen veya eski (serbest metin) değerlerde <see langword="null"/>.</summary>
    public static JobMessage? Parse(string? stored)
    {
        if (string.IsNullOrEmpty(stored))
        {
            return null;
        }

        var parts = stored.Split(Separator);
        if (!Enum.TryParse<JobMessageKind>(parts[0], ignoreCase: false, out var kind) || !Enum.IsDefined(kind))
        {
            return null;
        }

        var arguments = new int[parts.Length - 1];
        for (var i = 1; i < parts.Length; i++)
        {
            if (!int.TryParse(parts[i], NumberStyles.Integer, CultureInfo.InvariantCulture, out arguments[i - 1]))
            {
                return null;
            }
        }

        return new JobMessage(kind, arguments);
    }

    public bool Equals(JobMessage? other) =>
        other is not null && Kind == other.Kind && Arguments.SequenceEqual(other.Arguments);

    public override int GetHashCode() => HashCode.Combine(Kind, Arguments.Count);
}
