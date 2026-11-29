using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace MediaManager.Infrastructure.Persistence;

/// <summary>
/// Sistem zamanlarını UTC olarak yazar ve okurken <see cref="DateTimeKind.Utc"/> işaretler (ADR-0010).
/// Yerel saat olarak saklanması gereken alanlar (ör. fotoğraf çekim zamanı) bu dönüştürücüyü kullanmaz.
/// </summary>
internal sealed class UtcDateTimeConverter() : ValueConverter<DateTime, DateTime>(
    value => ToUtc(value),
    stored => DateTime.SpecifyKind(stored, DateTimeKind.Utc))
{
    /// <summary>Yerel saat UTC'ye çevrilir; belirtilmemiş tür UTC kabul edilir.</summary>
    internal static DateTime ToUtc(DateTime value) => value.Kind switch
    {
        DateTimeKind.Local => value.ToUniversalTime(),
        DateTimeKind.Unspecified => DateTime.SpecifyKind(value, DateTimeKind.Utc),
        _ => value,
    };
}
