using System.Security.Claims;
using System.Threading.RateLimiting;
using MediaManager.Application.Abstractions;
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
/// <item>Oturumsuz sayfa isteği giriş sayfasına, API isteği 401'e gider.</item>
/// <item>Security stamp 1 dakikada bir doğrulanır: parola değişimi ve hesap kapatma diğer oturumları düşürür.</item>
/// <item>Giriş formu gönderimi IP başına dakikada 10 ile sınırlıdır (429).</item>
/// </list>
/// </summary>
internal static class AuthenticationSetup
{
    internal const string CookieName = "__Host-mm";
    internal const string LoginPath = "/account/login";
    internal const string LogoutPath = "/account/logout";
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
        });
        services.Configure<SecurityStampValidatorOptions>(options => options.ValidationInterval = SecurityStampInterval);

        services.AddAuthorization(options =>
            options.FallbackPolicy = new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build());
        services.AddCascadingAuthenticationState();

        services.AddHttpContextAccessor();
        services.AddScoped<ICurrentUser, HttpContextCurrentUser>();

        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(context => IsLoginSubmission(context.Request)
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

    internal static bool IsLoginSubmission(HttpRequest request) =>
        HttpMethods.IsPost(request.Method) && request.Path.Equals(LoginPath, StringComparison.OrdinalIgnoreCase);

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
