using System.Security.Claims;
using System.Threading.RateLimiting;
using MediaManager.Application.Abstractions;
using MediaManager.Application.Accounts;
using MediaManager.Application.Users;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using MediaManager.Web.Resources;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Localization;

namespace MediaManager.Web.Security;

/// <summary>
/// Kimlik çerezi, yetkilendirme ve giriş hız sınırı (Architecture §5.1–5.2, İB 5.3):
/// <list type="bullet">
/// <item>Çerez <c>__Host-mm</c>: HttpOnly, Secure, SameSite=Strict. "Beni hatırla" yoksa tarayıcı oturumu, varsa 30 gün kayan.</item>
/// <item>Varsayılan politika: oturum açılmış olmalı. Açık sayfalar (<c>[AllowAnonymous]</c>): giriş, kurulum, hata sayfaları,
/// statik dosyalar, dil/tema tercihi.</item>
/// <item><c>Administrator</c> politikası: yalnızca SuperAdmin ve Admin (ör. <c>/health</c>).</item>
/// <item>Oturumsuz sayfa isteği giriş sayfasına, API isteği 401'e gider.</item>
/// <item>Security stamp 1 dakikada bir doğrulanır: parola değişimi ve hesap kapatma diğer oturumları düşürür.</item>
/// <item>Giriş, 2FA, yeniden kimlik doğrulama ve davetle kayıt formu gönderimi IP başına dakikada 10 ile sınırlıdır (429).</item>
/// <item>2FA bekleyen giriş ve güvenilir cihaz çerezleri de <c>__Host-</c>, HttpOnly, Secure, SameSite=Strict.</item>
/// <item><c>ManageUsers</c> politikası: SuperAdmin, Admin ve FamilyAdmin (kullanıcı yönetimi ekranları).</item>
/// </list>
/// </summary>
internal static class AuthenticationSetup
{
    internal const string CookieName = "__Host-mm";
    internal const string LoginPath = "/account/login";
    internal const string LogoutPath = "/account/logout";
    internal const string PasswordPath = "/account/password";
    internal const string SessionsPath = "/account/sessions";
    internal const string RegisterPath = "/account/register";
    internal const string TwoFactorLoginPath = "/account/login/2fa";
    internal const string ReauthenticatePath = "/account/reauth";
    internal const string TwoFactorPath = "/account/two-factor";

    /// <summary>İkinci adımı bekleyen giriş (5 dk) ve güvenilir cihaz (30 gün) çerezleri.</summary>
    internal const string TwoFactorPendingCookieName = "__Host-mm.2fa";
    internal const string TrustedDeviceCookieName = "__Host-mm.trusted";

    /// <summary>Kalıcı cihaz çerezi: aynı tarayıcıdan yapılan girişler aynı cihaz kaydına bağlanır.</summary>
    internal const string DeviceCookieName = "mm.device";

    /// <summary>Yalnızca SuperAdmin ve Admin (sunucu bilgisi, yönetim uçları).</summary>
    internal const string AdministratorPolicy = "Administrator";

    /// <summary>Kullanıcı yönetimi ekranları: SuperAdmin, Admin ve FamilyAdmin (kapsam servis katmanında daraltılır).</summary>
    internal const string ManageUsersPolicy = "ManageUsers";
    internal const int LoginPermitsPerMinute = 10;
    internal static readonly TimeSpan PersistentLifetime = TimeSpan.FromDays(30);
    internal static readonly TimeSpan SecurityStampInterval = TimeSpan.FromMinutes(1);

    private static readonly string[] PreservedClaimTypes = [AppClaimTypes.SessionId, AppClaimTypes.AuthenticatedAt];

    public static IServiceCollection AddMediaManagerAuthentication(this IServiceCollection services)
    {
        services.AddAuthentication(IdentityConstants.ApplicationScheme).AddIdentityCookies();
        services.ConfigureApplicationCookie(options =>
        {
            options.Cookie.Name = CookieName;
            options.Cookie.HttpOnly = true;
            options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
            options.Cookie.SameSite = SameSiteMode.Strict;
            options.Cookie.Path = "/";
            options.ExpireTimeSpan = PersistentLifetime;
            options.SlidingExpiration = true;
            options.LoginPath = LoginPath;
            options.LogoutPath = LogoutPath;
            options.Events.OnRedirectToLogin = context => RedirectOrStatus(context.HttpContext, context.RedirectUri, StatusCodes.Status401Unauthorized);
            options.Events.OnRedirectToAccessDenied = context => RedirectOrStatus(context.HttpContext, null, StatusCodes.Status403Forbidden);
            options.Events.OnValidatePrincipal = ValidatePrincipalAsync;
        });
        services.Configure<CookieAuthenticationOptions>(IdentityConstants.TwoFactorUserIdScheme, options => Harden(options, TwoFactorPendingCookieName));
        services.Configure<CookieAuthenticationOptions>(IdentityConstants.TwoFactorRememberMeScheme, options =>
        {
            Harden(options, TrustedDeviceCookieName);
            options.ExpireTimeSpan = PersistentLifetime;
        });
        services.Configure<SecurityStampValidatorOptions>(options =>
        {
            options.ValidationInterval = SecurityStampInterval;

            // Security stamp doğrulaması principal'ı yeniden üretirken özel claim'leri düşürür; oturum kimliği ve kimlik doğrulama
            // zamanı korunmalıdır, yoksa kullanıcı her dakika oturumdan düşer ve yeniden kimlik doğrulama sıfırlanır.
            options.OnRefreshingPrincipal = context =>
            {
                if (context.NewPrincipal?.Identity is ClaimsIdentity identity && context.CurrentPrincipal is { } current)
                {
                    foreach (var type in PreservedClaimTypes)
                    {
                        if (current.FindFirst(type) is { } claim)
                        {
                            identity.AddClaim(new Claim(claim.Type, claim.Value, claim.ValueType));
                        }
                    }
                }

                return Task.CompletedTask;
            };
        });

        services.AddAuthorization(options =>
        {
            options.FallbackPolicy = new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build();
            options.AddPolicy(AdministratorPolicy, policy => policy.RequireRole(AppRoles.SuperAdmin, AppRoles.Admin));
            options.AddPolicy(ManageUsersPolicy, policy => policy.RequireRole(AppRoles.SuperAdmin, AppRoles.Admin, AppRoles.FamilyAdmin));
        });
        services.AddCascadingAuthenticationState();

        services.AddHttpContextAccessor();
        services.AddScoped<ICurrentUser, HttpContextCurrentUser>();

        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(context => IsThrottledSubmission(context.Request)
                ? RateLimitPartition.GetFixedWindowLimiter(
                    context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                    _ => new FixedWindowRateLimiterOptions { PermitLimit = LoginPermitsPerMinute, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 })
                : RateLimitPartition.GetNoLimiter("unlimited"));
            options.OnRejected = async (context, cancellationToken) =>
            {
                var text = context.HttpContext.RequestServices.GetRequiredService<IStringLocalizer<AccountText>>()["Login.Throttled"];
                context.HttpContext.Response.ContentType = "text/plain; charset=utf-8";
                await context.HttpContext.Response.WriteAsync(text, cancellationToken);
            };
        });

        return services;
    }

    /// <summary>
    /// Her istekte: önce security stamp (parola değişimi, hesap kapatma), sonra sunucu tarafı oturum (ADR-0014). Oturum
    /// kimliği olmayan, iptal edilmiş veya süresi dolmuş oturumun çerezi geçersiz sayılır ve silinir.
    /// </summary>
    internal static async Task ValidatePrincipalAsync(CookieValidatePrincipalContext context)
    {
        await SecurityStampValidator.ValidatePrincipalAsync(context);
        if (context.Principal is not { } principal)
        {
            return;
        }

        var http = context.HttpContext;
        var valid = Guid.TryParse(principal.FindFirstValue(ClaimTypes.NameIdentifier), out var userId)
            && Guid.TryParse(principal.FindFirstValue(AppClaimTypes.SessionId), out var sessionId)
            && await http.RequestServices.GetRequiredService<SessionService>()
                .IsValidAsync(sessionId, userId, http.Connection.RemoteIpAddress?.ToString(), http.RequestAborted);
        if (!valid)
        {
            context.RejectPrincipal();
            await http.SignOutAsync(IdentityConstants.ApplicationScheme);
        }
    }

    /// <summary>Giriş, 2FA, yeniden kimlik doğrulama ve davetle kayıt formu gönderimleri (parola ve kod deneme saldırılarına karşı).</summary>
    internal static bool IsThrottledSubmission(HttpRequest request) =>
        HttpMethods.IsPost(request.Method) && ThrottledPaths.Any(path => request.Path.Equals(path, StringComparison.OrdinalIgnoreCase));

    private static readonly string[] ThrottledPaths = [LoginPath, TwoFactorLoginPath, ReauthenticatePath, RegisterPath];

    /// <summary>Ek Identity çerezleri de kimlik çereziyle aynı kurallara uyar: HttpOnly, Secure, SameSite=Strict, <c>__Host-</c>.</summary>
    private static void Harden(CookieAuthenticationOptions options, string name)
    {
        options.Cookie.Name = name;
        options.Cookie.HttpOnly = true;
        options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
        options.Cookie.SameSite = SameSiteMode.Strict;
        options.Cookie.Path = "/";
    }

    private static Task RedirectOrStatus(HttpContext context, string? redirectUri, int apiStatus)
    {
        if (context.Request.Path.StartsWithSegments("/api", StringComparison.OrdinalIgnoreCase) || redirectUri is null)
        {
            context.Response.StatusCode = apiStatus;
            return Task.CompletedTask;
        }

        context.Response.Redirect(redirectUri);
        return Task.CompletedTask;
    }
}

/// <summary>Oturumdaki kullanıcı (kimlik çerezindeki <see cref="ClaimTypes.NameIdentifier"/>).</summary>
internal sealed class HttpContextCurrentUser(IHttpContextAccessor accessor) : ICurrentUser
{
    public Guid UserId =>
        Guid.TryParse(accessor.HttpContext?.User.FindFirstValue(ClaimTypes.NameIdentifier), out var id)
            ? id
            // Yetkilendirme politikası oturumsuz isteği buraya ulaştırmaz; ulaşırsa programlama hatasıdır.
            : throw new InvalidOperationException("Oturum açmış kullanıcı yok.");
}
