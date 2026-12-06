using MediaManager.Application.Abstractions;
using MediaManager.Domain.Operations;
using Microsoft.EntityFrameworkCore;

namespace MediaManager.Application.Audit;

/// <summary>Audit listesi filtresi. Tarihler sunucunun yerel günüdür; <paramref name="Category"/> eylem önekidir (ör. <c>auth</c>).</summary>
public sealed record AuditFilter(string? Category, Guid? UserId, DateOnly? From, DateOnly? To, int Page);

/// <summary>Audit satırı; kullanıcı adı silinmiş kullanıcıda <c>null</c>.</summary>
public sealed record AuditRow(
    Guid Id, DateTime Timestamp, AuditActor Actor, Guid? UserId, string? UserName, string Action, string? TargetType, string? TargetId,
    string? IpAddress, string? DetailsJson);

/// <summary>Audit sayfası: satırlar, sayfa bilgisi ve filtre seçenekleri.</summary>
public sealed record AuditPage(IReadOnlyList<AuditRow> Rows, int Total, int Page, int PageCount, IReadOnlyList<UserOption> Users);

/// <summary>Kullanıcı filtresi seçeneği.</summary>
public sealed record UserOption(Guid Id, string Name);

/// <summary>
/// Audit log görüntüleyici (İB 10.3). Yalnızca SuperAdmin/Admin sayfasından çağrılır. En yeni kayıt önce, sayfa başına 50 satır;
/// IX (Timestamp DESC), IX (UserId, Timestamp DESC) ve IX (Action) indeksleri kullanılır.
/// </summary>
public sealed class AuditQueries(IMediaDbContext db, IUserAccounts accounts, TimeProvider timeProvider)
{
    internal const int PageSize = 50;

    /// <summary>Filtrede gösterilen eylem kategorileri (eylem kodlarının önekleri).</summary>
    public static readonly IReadOnlyList<string> Categories = ["auth", "user", "invitation", "library", "settings", "backup", "setup", "cli"];

    public async Task<AuditPage> ListAsync(AuditFilter filter, CancellationToken cancellationToken)
    {
        var entries = db.AuditLog.AsNoTracking();
        if (filter.Category is { Length: > 0 } category && Categories.Contains(category, StringComparer.Ordinal))
        {
            var prefix = category + ".";
            entries = entries.Where(e => e.Action.StartsWith(prefix));
        }

        if (filter.UserId is { } userId)
        {
            entries = entries.Where(e => e.UserId == userId);
        }

        var zone = timeProvider.LocalTimeZone;
        if (filter.From is { } from)
        {
            var start = TimeZoneInfo.ConvertTimeToUtc(from.ToDateTime(TimeOnly.MinValue), zone);
            entries = entries.Where(e => e.Timestamp >= start);
        }

        if (filter.To is { } to)
        {
            var end = TimeZoneInfo.ConvertTimeToUtc(to.AddDays(1).ToDateTime(TimeOnly.MinValue), zone);
            entries = entries.Where(e => e.Timestamp < end);
        }

        var total = await entries.CountAsync(cancellationToken);
        var pageCount = Math.Max(1, (total + PageSize - 1) / PageSize);
        var page = Math.Clamp(filter.Page, 1, pageCount);
        var rows = await entries
            .OrderByDescending(e => e.Timestamp)
            .Skip((page - 1) * PageSize)
            .Take(PageSize)
            .ToListAsync(cancellationToken);

        var users = await accounts.ListAsync(cancellationToken);
        var names = users.ToDictionary(u => u.Id, u => u.UserName);
        return new AuditPage(
            rows.Select(e => new AuditRow(
                e.Id, e.Timestamp, e.Actor, e.UserId, e.UserId is { } id ? names.GetValueOrDefault(id) : null, e.Action, e.TargetType, e.TargetId,
                e.IpAddress, e.DetailsJson)).ToList(),
            total,
            page,
            pageCount,
            users.OrderBy(u => u.UserName, StringComparer.CurrentCultureIgnoreCase).Select(u => new UserOption(u.Id, u.UserName)).ToList());
    }
}
