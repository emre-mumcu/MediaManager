using System.Globalization;

namespace MediaManager.Infrastructure.Persistence.Sqlite;

/// <summary>
/// <c>MM_TR</c> SQLite collation'ı: Türk alfabesi sırası, büyük/küçük harf duyarsız (ADR-0021).
/// SQLite'ın <c>NOCASE</c>'i yalnızca ASCII'de çalıştığı için ı/İ, ş, ğ, ç, ö, ü harflerini yanlış sıralar.
/// </summary>
internal static class TurkishCollation
{
    internal const string Name = "MM_TR";

    private static readonly CompareInfo TurkishCompareInfo = CultureInfo.GetCultureInfo("tr-TR").CompareInfo;

    public static int Compare(string? x, string? y) =>
        TurkishCompareInfo.Compare(x, y, CompareOptions.IgnoreCase);
}
