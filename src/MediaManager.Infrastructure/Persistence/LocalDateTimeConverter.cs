using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace MediaManager.Infrastructure.Persistence;

/// <summary>
/// Saat dilimsiz yerel zamanlar (fotoğraf çekim zamanı; ADR-0010): değer olduğu gibi yazılır, okurken
/// <see cref="DateTimeKind.Unspecified"/> işaretlenir. UTC dönüştürücüsünün yerine yalnızca bu alanlarda kullanılır.
/// </summary>
internal sealed class LocalDateTimeConverter() : ValueConverter<DateTime, DateTime>(
    value => DateTime.SpecifyKind(value, DateTimeKind.Unspecified),
    stored => DateTime.SpecifyKind(stored, DateTimeKind.Unspecified));
