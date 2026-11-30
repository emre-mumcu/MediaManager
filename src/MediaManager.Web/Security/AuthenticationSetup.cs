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
/// <item>Giriş ve davetle kayıt formu gönderimi IP başına dakikada 10 ile sınırlıdır (429).</item>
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

    /// <summary>Kalıcı cihaz çerezi: aynı tarayıcıdan yapılan girişler aynı cihaz kaydına bağlanır.</summary>
    internal const string DeviceCookieName = "mm.device";

    /// <summary>Yalnızca SuperAdmin ve Admin (sunucu bilgisi, yönetim uçları).</summary>
    internal const string AdministratorPolicy = "Administrator";

    /// <summary>Kullanıcı yönetimi ekranları: SuperAdmin, Admin ve FamilyAdmin (kapsam servis katmanında daraltılır).</summary>
    internal const string ManageUsersPolicy = "ManageUsers";
    internal const int LoginPermitsPerMinute = 10;
    internal static readonly TimeSpan PersistentLifetime = TimeSpan.FromDays(30);
    internal static readonly TimeSpan SecurityStampInterval = TimeSpan.FromMinutes(1);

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
        services.Configure<SecurityStampValidatorOptions>(options =>
        {
            options.ValidationInterval = SecurityStampInterval;

            // Security stamp doğrulaması principal'ı yeniden üretirken özel claim'leri düşürür; oturum kimliği korunmalıdır,
            // yoksa kullanıcı her dakika oturumdan düşer.
            options.OnRefreshingPrincipal = context =>
            {
                if (context.CurrentPrincipal?.FindFirst(AppClaimTypes.SessionId) is { } session
                    && context.NewPrincipal?.Identity is ClaimsIdentity identity)
                {
                    identity.AddClaim(new Claim(session.Type, session.Value));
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

    /// <summary>Giriş ve davetle kayıt formu gönderimleri (parola ve kod deneme saldırılarına karşı).</summary>
    internal static bool IsThrottledSubmission(HttpRequest request) =>
        HttpMethods.IsPost(request.Method)
        && (request.Path.Equals(LoginPath, StringComparison.OrdinalIgnoreCase) || request.Path.Equals(RegisterPath, StringComparison.OrdinalIgnoreCase));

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
