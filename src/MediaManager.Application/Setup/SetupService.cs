using System.Globalization;
using System.Text.Json;
using MediaManager.Application.Abstractions;
using MediaManager.Application.Audit;
using MediaManager.Application.Users;
using MediaManager.Domain.Operations;
using Microsoft.EntityFrameworkCore;

namespace MediaManager.Application.Setup;

/// <summary>İlk kurulum formu (P0 §5).</summary>
/// <param name="UserName">SuperAdmin giriş adı.</param>
/// <param name="DisplayName">SuperAdmin görünen adı.</param>
/// <param name="Password">Parola.</param>
/// <param name="ConfirmPassword">Parola tekrarı.</param>
/// <param name="Culture">Sunucunun varsayılan dili; arayüz tarafından desteklenen kültürler arasından doğrulanır.</param>
/// <param name="FfmpegDirectory">FFmpeg dizini; boşsa PATH'te aranır.</param>
public sealed record SetupRequest(
    string UserName,
    string DisplayName,
    string Password,
    string ConfirmPassword,
    string Culture,
    string? FfmpegDirectory);

/// <summary>Kurulum hatası (ADR-0031).</summary>
public enum SetupError
{
    AlreadyCompleted,
    PasswordMismatch,
    FfmpegNotFound,
}

/// <summary>Kurulumun sonucu: kurulum hataları veya hesap hataları.</summary>
public sealed record SetupResult(bool Succeeded, IReadOnlyList<SetupError> Errors, IReadOnlyList<AccountError> AccountErrors)
{
    public static SetupResult Ok() => new(true, [], []);

    public static SetupResult Fail(SetupError error) => new(false, [error], []);

    public static SetupResult Fail(IReadOnlyList<AccountError> errors) => new(false, [], errors);
}

/// <summary>
/// İlk kurulum (Architecture §5.6): SuperAdmin hesabı, varsayılan dil ve FFmpeg dizini. Kurulum bir kez yapılır;
/// tamamlandığı <c>ServerSetting</c> tablosuna yazılır ve <c>/setup</c> kalıcı olarak kapanır. Veri dizinleri kurulumdan
/// önce belirlenir (veritabanı oradadır) ve sihirbazda yalnızca gösterilir (kullanıcı kararı, 2026-11-29).
/// </summary>
public sealed class SetupService(
    IMediaDbContext db,
    IUserAccounts accounts,
    IFfmpegConfiguration ffmpeg,
    SetupState state,
    TimeProvider timeProvider)
{
    public const string CompletedAtKey = "Setup.CompletedAt";
    public const string DefaultCultureKey = "Localization.DefaultCulture";

    /// <summary>Aynı süreçte iki kurulumun birlikte tamamlanmasını önler.</summary>
    private static readonly SemaphoreSlim CompletionLock = new(1, 1);

    public async Task<bool> IsCompletedAsync(CancellationToken cancellationToken)
    {
        if (state.IsCompleted)
        {
            return true;
        }

        var completed = await db.ServerSettings.AsNoTracking().AnyAsync(s => s.Key == CompletedAtKey, cancellationToken);
        if (completed)
        {
            state.MarkCompleted();
        }

        return completed;
    }

    /// <summary>Sunucunun varsayılan dili (kurulumda seçilen); seçilmediyse <see langword="null"/>.</summary>
    public async Task<string?> GetDefaultCultureAsync(CancellationToken cancellationToken)
    {
        if (state.DefaultCulture is { } cached)
        {
            return cached;
        }

        var stored = await db.ServerSettings.AsNoTracking()
            .Where(s => s.Key == DefaultCultureKey)
            .Select(s => s.ValueJson)
            .SingleOrDefaultAsync(cancellationToken);
        var culture = stored is null ? null : JsonSerializer.Deserialize<string>(stored);
        if (culture is not null)
        {
            state.SetDefaultCulture(culture);
        }

        return culture;
    }

    /// <summary>
    /// Başlangıçta çalışır: Phase 3'ten kalan geçici yerel kullanıcının izleme verisi varsa ve bir SuperAdmin varsa ona
    /// aktarılır (kurulum İB 5.3'ten önce tamamlanmış veritabanları için). Kurulum sırasında aynı aktarım yeni yöneticiye
    /// yapılır.
    /// </summary>
    public async Task AdoptLegacyDevelopmentDataAsync(CancellationToken cancellationToken)
    {
        if (!await db.UserItemData.AnyAsync(data => data.UserId == LegacyDevelopmentUser.Id, cancellationToken))
        {
            return;
        }

        if (await accounts.FirstInRoleAsync(AppRoles.SuperAdmin, cancellationToken) is { } adminId)
        {
            await TransferLegacyDataAsync(adminId, cancellationToken);
        }
    }

    public async Task<SetupResult> CompleteAsync(SetupRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!string.Equals(request.Password, request.ConfirmPassword, StringComparison.Ordinal))
        {
            return SetupResult.Fail(SetupError.PasswordMismatch);
        }

        await CompletionLock.WaitAsync(cancellationToken);
        try
        {
            if (await IsCompletedAsync(cancellationToken) || await accounts.AnyAsync(cancellationToken))
            {
                return SetupResult.Fail(SetupError.AlreadyCompleted);
            }

            // Açıkça verilen dizin geçerli olmalıdır; boş bırakılırsa PATH denenir ve bulunamaması kurulumu engellemez.
            var directory = string.IsNullOrWhiteSpace(request.FfmpegDirectory) ? null : request.FfmpegDirectory.Trim();
            if (directory is not null && !(await ffmpeg.CheckAsync(directory, cancellationToken)).IsAvailable)
            {
                return SetupResult.Fail(SetupError.FfmpegNotFound);
            }

            var account = await accounts.CreateAsync(
                new NewUserAccount(request.UserName, request.DisplayName, request.Password, request.Culture, AppRoles.SuperAdmin),
                cancellationToken);
            if (!account.Succeeded)
            {
                return SetupResult.Fail(account.Errors);
            }

            await TransferLegacyDataAsync(account.UserId!.Value, cancellationToken);

            await ffmpeg.SaveAsync(directory, cancellationToken);

            var now = timeProvider.GetUtcNow().UtcDateTime;
            db.ServerSettings.Add(new ServerSetting(DefaultCultureKey, JsonSerializer.Serialize(request.Culture), now, account.UserId));
            db.ServerSettings.Add(new ServerSetting(
                CompletedAtKey,
                JsonSerializer.Serialize(now.ToString("O", CultureInfo.InvariantCulture)),
                now,
                account.UserId));
            db.AuditLog.Add(AuditEntry.Create(AuditActor.User, AuditActions.SetupCompleted, now, account.UserId));
            await db.SaveChangesAsync(cancellationToken);

            state.SetDefaultCulture(request.Culture);
            state.MarkCompleted();
            return SetupResult.Ok();
        }
        finally
        {
            CompletionLock.Release();
        }
    }

    /// <summary>Phase 3'ten kalan geçici yerel kullanıcının izleme verisini verilen yöneticiye aktarır (ADR-0032).</summary>
    private Task<int> TransferLegacyDataAsync(Guid adminId, CancellationToken cancellationToken) =>
        db.UserItemData
            .Where(data => data.UserId == LegacyDevelopmentUser.Id)
            .ExecuteUpdateAsync(set => set.SetProperty(data => data.UserId, adminId), cancellationToken);
}

/// <summary>
/// Kurulum durumunun süreç içi önbelleği. Kurulum tamamlandıktan sonra her istekte veritabanına gidilmez;
/// tamamlanma geri alınamaz (yalnızca restore ile değişir, uygulama o durumda yeniden başlar).
/// </summary>
public sealed class SetupState
{
    private volatile bool _completed;
    private volatile string? _defaultCulture;

    public bool IsCompleted => _completed;

    public string? DefaultCulture => _defaultCulture;

    public void MarkCompleted() => _completed = true;

    public void SetDefaultCulture(string culture) => _defaultCulture = culture;
}
