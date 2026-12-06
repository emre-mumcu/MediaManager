using System.Text.Json;
using MediaManager.Application.Abstractions;
using MediaManager.Application.Audit;
using MediaManager.Domain.Operations;

namespace MediaManager.Application.Settings;

/// <summary>Kaydetme sonucu: geçersizse hata anahtarları.</summary>
public sealed record SettingsSaveResult(IReadOnlyList<string> Errors)
{
    public bool Succeeded => Errors.Count == 0;
}

/// <summary>
/// Sunucu ayarları (İB 10.2). Yalnızca SuperAdmin/Admin sayfasından çağrılır. Kaydedilen değerler hemen geçerli olur
/// (canlı okunan ayarlar); arka plan tarama açık/kapalı ayarı uygulama yeniden başlayınca uygulanır. Her değişiklik audit kaydı üretir.
/// </summary>
public sealed class SettingsService(ISettingsStore store, IMediaDbContext db, ICurrentUser currentUser, TimeProvider timeProvider)
{
    public EditableSettings Current() => store.Current();

    public async Task<SettingsSaveResult> SaveAsync(EditableSettings settings, string? ipAddress, CancellationToken cancellationToken)
    {
        var errors = settings.Validate();
        if (errors.Count > 0)
        {
            return new SettingsSaveResult(errors);
        }

        var userId = currentUser.UserId;
        await store.SaveAsync(settings, userId, cancellationToken);
        db.AuditLog.Add(AuditEntry.Create(
            AuditActor.User, AuditActions.ServerSettingsChanged, timeProvider.GetUtcNow().UtcDateTime, userId, ipAddress: ipAddress,
            detailsJson: JsonSerializer.Serialize(settings)));
        await db.SaveChangesAsync(cancellationToken);
        return new SettingsSaveResult([]);
    }
}
