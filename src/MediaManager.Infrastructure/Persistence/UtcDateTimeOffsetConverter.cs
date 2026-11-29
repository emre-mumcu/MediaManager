using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace MediaManager.Infrastructure.Persistence;

/// <summary>
/// ADR-0010 istisnası: kendi modelimizde <see cref="DateTimeOffset"/> kullanılmaz, ancak ASP.NET Core Identity'nin
/// <c>LockoutEnd</c> özelliği bu tiptedir ve değiştirilemez. Sütun UTC <see cref="DateTime"/> olarak saklanır; böylece
/// SQLite'ta sıralanabilir ve karşılaştırılabilir.
/// </summary>
internal sealed class UtcDateTimeOffsetConverter() : ValueConverter<DateTimeOffset, DateTime>(
    value => value.UtcDateTime,
    value => new DateTimeOffset(DateTime.SpecifyKind(value, DateTimeKind.Utc)));
