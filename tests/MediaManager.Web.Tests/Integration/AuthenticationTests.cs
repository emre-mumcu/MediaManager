using System.Net;
using System.Net.Http.Headers;
using MediaManager.Application.Audit;
using MediaManager.Infrastructure.Identity;
using MediaManager.Infrastructure.Persistence;
using MediaManager.Web.Tests.Infrastructure;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace MediaManager.Web.Tests.Integration;

/// <summary>
/// Giriş, çıkış, kimlik çerezi, kilitleme ve hız sınırı (İB 5.3a; Architecture §5.1–5.2; Phase 5 kabul kriteri 6).
/// Gerçek kimlik çereziyle çalışır (<see cref="MediaManagerWebFactory.WithRealAuthentication"/>).
/// </summary>
public sealed class AuthenticationTests
{
    private const string WrongPasswordMessage = "Kullanıcı adı veya parola hatalı.";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Anonymous_pages_redirect_to_login_and_apis_get_401()
    {
        using var factory = new MediaManagerWebFactory().WithRealAuthentication();
        using var client = factory.CreateClient(MediaManagerWebFactory.NoRedirect());

        using var page = await client.SendAsync(PageRequest("/libraries"), Ct);
        Assert.Equal(HttpStatusCode.Redirect, page.StatusCode);
        Assert.Equal("/account/login?ReturnUrl=%2Flibraries", page.Headers.Location!.PathAndQuery);

        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync($"/api/img/{Guid.CreateVersion7()}/poster", Ct)).StatusCode);
        using var progress = new HttpRequestMessage(HttpMethod.Post, "/api/progress")
        {
            Content = new StringContent("""{"fileId":"019a0000-0000-7000-8000-000000000009","positionSeconds":10}""", MediaTypeHeaderValue.Parse("application/json")),
        };
        progress.Headers.Add("X-MM-Request", "1");
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.SendAsync(progress, Ct)).StatusCode);

        Assert.Equal(HttpStatusCode.OK, (await client.SendAsync(PageRequest("/account/login"), Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/css/app.css", Ct)).StatusCode);
    }

    [Fact]
    public async Task Sign_in_sets_a_strict_secure_host_cookie_and_returns_to_the_requested_page()
    {
        using var factory = new MediaManagerWebFactory().WithRealAuthentication();
        using var client = factory.CreateClient(MediaManagerWebFactory.NoRedirect());

        using var response = await SignInAsync(client, MediaManagerWebFactory.TestPassword, returnUrl: "/libraries");

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/libraries", response.Headers.Location!.AbsolutePath);
        var cookie = AuthCookie(response);
        Assert.Contains("secure", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("httponly", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("samesite=strict", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("path=/", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("expires=", cookie, StringComparison.OrdinalIgnoreCase); // "Beni hatırla" yok: tarayıcı oturumu

        using var libraries = await client.SendAsync(PageRequest("/libraries"), Ct);
        Assert.Equal(HttpStatusCode.OK, libraries.StatusCode);
        Assert.Contains("Test Kullanıcısı", await libraries.Content.ReadAsStringAsync(Ct), StringComparison.Ordinal);

        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<MediaDbContext>();
        Assert.True(await db.AuditLog.AnyAsync(e => e.Action == AuditActions.LoginSucceeded && e.UserId == factory.TestUserId, Ct));
        Assert.NotNull((await db.Users.SingleAsync(u => u.Id == factory.TestUserId, Ct)).LastLoginAt);
    }

    [Fact]
    public async Task Remember_me_makes_the_cookie_persistent()
    {
        using var factory = new MediaManagerWebFactory().WithRealAuthentication();
        using var client = factory.CreateClient(MediaManagerWebFactory.NoRedirect());

        using var response = await SignInAsync(client, MediaManagerWebFactory.TestPassword, remember: true);

        Assert.Contains("expires=", AuthCookie(response), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Wrong_password_and_unknown_user_get_the_same_message_without_echoing_the_password()
    {
        using var factory = new MediaManagerWebFactory().WithRealAuthentication();
        using var client = factory.CreateClient(MediaManagerWebFactory.NoRedirect());

        using var wrong = await SignInAsync(client, "yanlis-parola-xyz");
        using var unknown = await SignInAsync(client, "yanlis-parola-xyz", userName: "olmayan-kullanici");
        var wrongHtml = await wrong.Content.ReadAsStringAsync(Ct);
        var unknownHtml = await unknown.Content.ReadAsStringAsync(Ct);

        Assert.Contains(WrongPasswordMessage, wrongHtml, StringComparison.Ordinal);
        Assert.Contains(WrongPasswordMessage, unknownHtml, StringComparison.Ordinal);
        Assert.DoesNotContain("yanlis-parola-xyz", wrongHtml, StringComparison.Ordinal);
        Assert.False(wrong.Headers.TryGetValues("Set-Cookie", out var cookies) && cookies.Any(c => c.StartsWith("__Host-mm=", StringComparison.Ordinal)));

        await using var scope = factory.Services.CreateAsyncScope();
        var failures = await scope.ServiceProvider.GetRequiredService<MediaDbContext>().AuditLog
            .Where(e => e.Action == AuditActions.LoginFailed).ToListAsync(Ct);
        Assert.Equal(2, failures.Count);
        Assert.All(failures, e => Assert.DoesNotContain("yanlis-parola-xyz", e.DetailsJson ?? string.Empty, StringComparison.Ordinal));
    }

    [Fact]
    public async Task Five_failed_attempts_lock_the_account_even_for_the_right_password()
    {
        using var factory = new MediaManagerWebFactory().WithRealAuthentication();
        using var client = factory.CreateClient(MediaManagerWebFactory.NoRedirect());

        for (var attempt = 0; attempt < 5; attempt++)
        {
            using var _ = await SignInAsync(client, "yanlis-parola-xyz");
        }

        using var correct = await SignInAsync(client, MediaManagerWebFactory.TestPassword);

        Assert.Equal(HttpStatusCode.OK, correct.StatusCode);
        Assert.Contains("15 dakika süreyle kilitlendi", await correct.Content.ReadAsStringAsync(Ct), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Inactive_user_cannot_sign_in()
    {
        using var factory = new MediaManagerWebFactory().WithRealAuthentication();
        using var client = factory.CreateClient(MediaManagerWebFactory.NoRedirect());
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var user = (await users.FindByIdAsync(factory.TestUserId.ToString()))!;
            user.IsActive = false;
            await users.UpdateAsync(user);
        }

        using var response = await SignInAsync(client, MediaManagerWebFactory.TestPassword);

        Assert.Contains("devre dışı bırakılmış", await response.Content.ReadAsStringAsync(Ct), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("https://example.com/")]
    [InlineData("//example.com")]
    public async Task External_return_url_goes_home(string returnUrl)
    {
        using var factory = new MediaManagerWebFactory().WithRealAuthentication();
        using var client = factory.CreateClient(MediaManagerWebFactory.NoRedirect());

        using var response = await SignInAsync(client, MediaManagerWebFactory.TestPassword, returnUrl: returnUrl);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("localhost", response.Headers.Location!.IsAbsoluteUri ? response.Headers.Location.Host : "localhost");
        Assert.Equal("/", new Uri(client.BaseAddress!, response.Headers.Location).AbsolutePath);
    }

    [Fact]
    public async Task Sign_out_ends_the_session()
    {
        using var factory = new MediaManagerWebFactory().WithRealAuthentication();
        using var client = factory.CreateClient(MediaManagerWebFactory.NoRedirect());
        using (await SignInAsync(client, MediaManagerWebFactory.TestPassword))
        {
        }

        using var logout = await HtmlForms.PostAsync(client, "/libraries", "/account/logout", new Dictionary<string, string>(), Ct);

        Assert.Equal(HttpStatusCode.Redirect, logout.StatusCode);
        Assert.Equal("/account/login", logout.Headers.Location!.OriginalString);
        using var after = await client.SendAsync(PageRequest("/libraries"), Ct);
        Assert.Equal(HttpStatusCode.Redirect, after.StatusCode);

        await using var scope = factory.Services.CreateAsyncScope();
        Assert.True(await scope.ServiceProvider.GetRequiredService<MediaDbContext>().AuditLog.AnyAsync(e => e.Action == AuditActions.Logout, Ct));
    }

    [Fact]
    public async Task Sign_out_without_antiforgery_token_is_rejected()
    {
        using var factory = new MediaManagerWebFactory();
        using var client = factory.CreateClient(MediaManagerWebFactory.NoRedirect());

        using var response = await client.PostAsync("/account/logout", new FormUrlEncodedContent([]), Ct);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Login_submissions_are_rate_limited_per_address()
    {
        using var factory = new MediaManagerWebFactory().WithRealAuthentication();
        using var client = factory.CreateClient(MediaManagerWebFactory.NoRedirect());
        var statuses = new List<HttpStatusCode>();

        for (var request = 0; request < 11; request++)
        {
            using var response = await client.PostAsync("/account/login", new FormUrlEncodedContent([]), Ct);
            statuses.Add(response.StatusCode);
        }

        Assert.DoesNotContain(HttpStatusCode.TooManyRequests, statuses.Take(10));
        Assert.Equal(HttpStatusCode.TooManyRequests, statuses[^1]);
        Assert.Equal(HttpStatusCode.OK, (await client.SendAsync(PageRequest("/account/login"), Ct)).StatusCode); // GET sınırlanmaz
    }

    [Fact]
    public async Task Sign_in_applies_the_users_language()
    {
        using var factory = new MediaManagerWebFactory().WithRealAuthentication();
        using var client = factory.CreateClient(MediaManagerWebFactory.NoRedirect());
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var user = (await users.FindByIdAsync(factory.TestUserId.ToString()))!;
            user.PreferredCulture = "de-DE";
            await users.UpdateAsync(user);
        }

        using (await SignInAsync(client, MediaManagerWebFactory.TestPassword))
        {
        }

        using var home = await client.SendAsync(PageRequest("/"), Ct);
        Assert.Contains("<html lang=\"de\"", await home.Content.ReadAsStringAsync(Ct), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Signed_in_user_visiting_login_is_sent_home()
    {
        using var factory = new MediaManagerWebFactory().WithRealAuthentication();
        using var client = factory.CreateClient(MediaManagerWebFactory.NoRedirect());
        using (await SignInAsync(client, MediaManagerWebFactory.TestPassword))
        {
        }

        using var response = await client.SendAsync(PageRequest("/account/login"), Ct);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/", new Uri(client.BaseAddress!, response.Headers.Location!).AbsolutePath);
    }

    /// <summary>Risks S14 (İB 11.2): başarılı ve başarısız girişten sonra log dosyalarında parola ve kimlik çerezi geçmez.</summary>
    [Fact]
    public async Task Passwords_and_auth_cookies_do_not_reach_the_log_files()
    {
        const string wrongPassword = "Gizli-Yanlis-Parola-77";
        using var factory = new MediaManagerWebFactory().WithRealAuthentication();
        using var client = factory.CreateClient(MediaManagerWebFactory.NoRedirect());

        using var failed = await SignInAsync(client, wrongPassword);
        using var succeeded = await SignInAsync(client, MediaManagerWebFactory.TestPassword);
        var cookie = succeeded.Headers.GetValues("Set-Cookie").First(value => value.StartsWith("__Host-mm=", StringComparison.Ordinal));
        var cookieValue = cookie[(cookie.IndexOf('=', StringComparison.Ordinal) + 1)..cookie.IndexOf(';', StringComparison.Ordinal)];

        var logs = Directory.GetFiles(Path.Combine(factory.DataRoot, "Logs"), "mm-*.log");
        Assert.NotEmpty(logs);
        var text = string.Concat(logs.Select(ReadShared));
        Assert.NotEmpty(text);
        Assert.DoesNotContain(MediaManagerWebFactory.TestPassword, text, StringComparison.Ordinal);
        Assert.DoesNotContain(wrongPassword, text, StringComparison.Ordinal);
        Assert.DoesNotContain(cookieValue, text, StringComparison.Ordinal);
    }

    private static string ReadShared(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    private static Task<HttpResponseMessage> SignInAsync(
        HttpClient client, string password, bool remember = false, string? returnUrl = null, string userName = MediaManagerWebFactory.TestUserName)
    {
        var page = returnUrl is null ? "/account/login" : $"/account/login?ReturnUrl={Uri.EscapeDataString(returnUrl)}";
        var fields = new Dictionary<string, string>
        {
            ["Form.UserName"] = userName,
            ["Form.Password"] = password,
        };
        if (remember)
        {
            fields["Form.Remember"] = "true";
        }

        return HtmlForms.SubmitAsync(client, page, "login", fields, Ct);
    }

    private static string AuthCookie(HttpResponseMessage response) =>
        Assert.Single(response.Headers.GetValues("Set-Cookie"), value => value.StartsWith("__Host-mm=", StringComparison.Ordinal));

    private static HttpRequestMessage PageRequest(string url)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Accept.ParseAdd("text/html");
        return request;
    }
}
