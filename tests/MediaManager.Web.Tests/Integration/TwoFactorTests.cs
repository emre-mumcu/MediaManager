using System.Net;
using System.Text.RegularExpressions;
using MediaManager.Application.Abstractions;
using MediaManager.Application.Audit;
using MediaManager.Application.Users;
using MediaManager.Infrastructure.Identity;
using MediaManager.Infrastructure.Persistence;
using MediaManager.Testing;
using MediaManager.Web.Tests.Infrastructure;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static MediaManager.Web.Tests.Integration.UserManagementTests;

namespace MediaManager.Web.Tests.Integration;

/// <summary>
/// TOTP 2FA, güvenilir cihaz, yeniden kimlik doğrulama, yöneticiler için zorunlu 2FA, 2FA sıfırlama ve hesap silme
/// (İB 5.6; P0 §5; Architecture §5.3–5.4; Phase 5 kabul kriterleri 2 ve 6). Giriş akışı testleri gerçek kimlik çerezini kullanır.
/// </summary>
public sealed partial class TwoFactorTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Enabled_two_factor_asks_for_a_code_and_accepts_each_recovery_code_once()
    {
        using var factory = new MediaManagerWebFactory().WithRealAuthentication();
        using var client = factory.CreateClient(MediaManagerWebFactory.NoRedirect());
        using (await SignInAsync(client, MediaManagerWebFactory.TestUserName, MediaManagerWebFactory.TestPassword))
        {
        }

        var key = await SetupKeyAsync(client);
        using (var wrong = await EnableAsync(client, "000000"))
        {
            Assert.Contains("Kod doğrulanamadı.", await wrong.Content.ReadAsStringAsync(Ct), StringComparison.Ordinal);
        }

        using var enabled = await EnableAsync(client, Totp.Compute(key, DateTimeOffset.UtcNow));
        var enabledHtml = await enabled.Content.ReadAsStringAsync(Ct);
        Assert.Contains("İki adımlı doğrulama açıldı.", enabledHtml, StringComparison.Ordinal);
        var recoveryCodes = RecoveryCodes(enabledHtml);
        Assert.Equal(10, recoveryCodes.Count);

        // Yeni giriş: parola doğru olsa da ikinci adım istenir; o ana kadar oturum açılmaz.
        using var fresh = factory.CreateClient(MediaManagerWebFactory.NoRedirect());
        using (var login = await SignInAsync(fresh, MediaManagerWebFactory.TestUserName, MediaManagerWebFactory.TestPassword))
        {
            Assert.Equal(HttpStatusCode.Redirect, login.StatusCode);
            Assert.Contains("account/login/2fa", login.Headers.Location!.ToString(), StringComparison.Ordinal);
            var pending = Assert.Single(login.Headers.GetValues("Set-Cookie"), c => c.StartsWith("__Host-mm.2fa=", StringComparison.Ordinal));
            Assert.Contains("secure", pending, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("httponly", pending, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("samesite=strict", pending, StringComparison.OrdinalIgnoreCase);
        }

        Assert.Equal(HttpStatusCode.Redirect, (await fresh.SendAsync(PageRequest("/"), Ct)).StatusCode);
        using (var bad = await SecondStepAsync(fresh, "123456"))
        {
            Assert.Contains("Kod hatalı.", await bad.Content.ReadAsStringAsync(Ct), StringComparison.Ordinal);
        }

        using (var good = await SecondStepAsync(fresh, Totp.Compute(key, DateTimeOffset.UtcNow)))
        {
            Assert.Equal(HttpStatusCode.Redirect, good.StatusCode);
        }

        Assert.Equal(HttpStatusCode.OK, (await fresh.SendAsync(PageRequest("/"), Ct)).StatusCode);

        // Kurtarma kodu: bir kez geçerli.
        using var phone = factory.CreateClient(MediaManagerWebFactory.NoRedirect());
        using (await SignInAsync(phone, MediaManagerWebFactory.TestUserName, MediaManagerWebFactory.TestPassword))
        using (var recovered = await SecondStepAsync(phone, recoveryCodes[0].ToLowerInvariant(), recovery: true))
        {
            Assert.Equal(HttpStatusCode.Redirect, recovered.StatusCode);
        }

        using var tablet = factory.CreateClient(MediaManagerWebFactory.NoRedirect());
        using (await SignInAsync(tablet, MediaManagerWebFactory.TestUserName, MediaManagerWebFactory.TestPassword))
        using (var reused = await SecondStepAsync(tablet, recoveryCodes[0], recovery: true))
        {
            Assert.Contains("Kod hatalı.", await reused.Content.ReadAsStringAsync(Ct), StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task Remembered_device_skips_the_second_step_until_trusted_devices_are_forgotten()
    {
        using var factory = new MediaManagerWebFactory().WithRealAuthentication();
        var key = await EnableForTesterAsync(factory);
        using var client = factory.CreateClient(MediaManagerWebFactory.NoRedirect());
        using (await SignInAsync(client, MediaManagerWebFactory.TestUserName, MediaManagerWebFactory.TestPassword))
        using (var remembered = await SecondStepAsync(client, Totp.Compute(key, DateTimeOffset.UtcNow), remember: true))
        {
            Assert.Contains(remembered.Headers.GetValues("Set-Cookie"), c => c.StartsWith("__Host-mm.trusted=", StringComparison.Ordinal));
        }

        await SignOutAsync(client);
        using (var again = await SignInAsync(client, MediaManagerWebFactory.TestUserName, MediaManagerWebFactory.TestPassword))
        {
            Assert.DoesNotContain("2fa", again.Headers.Location!.ToString(), StringComparison.Ordinal);
        }

        using (var forget = await HtmlForms.SubmitAsync(client, "/account/two-factor", "forget-devices", new Dictionary<string, string>(), Ct))
        {
            Assert.Contains("Güvenilir cihazlar unutuldu.", await forget.Content.ReadAsStringAsync(Ct), StringComparison.Ordinal);
        }

        await SignOutAsync(client);
        using var afterForget = await SignInAsync(client, MediaManagerWebFactory.TestUserName, MediaManagerWebFactory.TestPassword);
        Assert.Contains("account/login/2fa", afterForget.Headers.Location!.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Wrong_codes_count_towards_lockout_and_a_missing_pending_sign_in_returns_to_login()
    {
        using var factory = new MediaManagerWebFactory().WithRealAuthentication();
        await EnableForTesterAsync(factory);
        using var client = factory.CreateClient(MediaManagerWebFactory.NoRedirect());

        using (var direct = await client.SendAsync(PageRequest("/account/login/2fa"), Ct))
        {
            Assert.Equal(HttpStatusCode.Redirect, direct.StatusCode);
            Assert.EndsWith("account/login", direct.Headers.Location!.ToString(), StringComparison.Ordinal);
        }

        using (await SignInAsync(client, MediaManagerWebFactory.TestUserName, MediaManagerWebFactory.TestPassword))
        {
        }

        string html = string.Empty;
        for (var i = 0; i < 5; i++)
        {
            using var response = await SecondStepAsync(client, "000000");
            html = await response.Content.ReadAsStringAsync(Ct);
        }

        Assert.Contains("kilitlendi", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Sensitive_pages_require_recent_authentication()
    {
        var clock = new FixedTimeProvider(DateTimeOffset.UtcNow);
        using var factory = new MediaManagerWebFactory()
            .WithRealAuthentication()
            .WithServices(services => services.AddSingleton<TimeProvider>(clock));
        using var client = factory.CreateClient(MediaManagerWebFactory.NoRedirect());
        using (await SignInAsync(client, MediaManagerWebFactory.TestUserName, MediaManagerWebFactory.TestPassword))
        {
        }

        Assert.Equal(HttpStatusCode.OK, (await client.SendAsync(PageRequest("/account/password"), Ct)).StatusCode);
        clock.Now = clock.Now.AddMinutes(11);

        foreach (var page in new[] { "/account/password", "/account/two-factor" })
        {
            using var stale = await client.SendAsync(PageRequest(page), Ct);
            Assert.Equal(HttpStatusCode.Redirect, stale.StatusCode);
            Assert.Contains($"account/reauth?ReturnUrl={Uri.EscapeDataString(page)}", stale.Headers.Location!.ToString(), StringComparison.Ordinal);
        }

        using (var wrong = await ReauthenticateAsync(client, "/account/password", "yanlis-parola-xyz"))
        {
            Assert.Contains("Parola veya kod hatalı.", await wrong.Content.ReadAsStringAsync(Ct), StringComparison.Ordinal);
        }

        using (var right = await ReauthenticateAsync(client, "/account/password", MediaManagerWebFactory.TestPassword))
        {
            Assert.Equal(HttpStatusCode.Redirect, right.StatusCode);
            Assert.EndsWith("/account/password", right.Headers.Location!.ToString(), StringComparison.Ordinal);
        }

        Assert.Equal(HttpStatusCode.OK, (await client.SendAsync(PageRequest("/account/password"), Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.SendAsync(PageRequest("/account/two-factor"), Ct)).StatusCode);
    }

    [Fact]
    public async Task Administrators_without_two_factor_are_sent_to_setup_when_it_is_required()
    {
        using var factory = new MediaManagerWebFactory();
        var admin = await factory.CreateUserAsync("yonetici", AppRoles.Admin);
        var user = await factory.CreateUserAsync("ayse", AppRoles.User);
        using var superAdmin = ClientFor(factory, null);
        using var adminClient = ClientFor(factory, admin);

        // Admin ayarı göremez ve değiştiremez; yalnızca SuperAdmin.
        Assert.DoesNotContain("security-settings", await adminClient.GetStringAsync("/admin/users", Ct), StringComparison.Ordinal);
        using (await HtmlForms.SubmitAsync(adminClient, "/admin/users", "security-settings", new Dictionary<string, string> { ["RequireAdminTwoFactor"] = "true" }, Ct))
        {
        }

        Assert.Equal(HttpStatusCode.OK, (await adminClient.SendAsync(PageRequest("/"), Ct)).StatusCode);

        using (var saved = await HtmlForms.SubmitAsync(superAdmin, "/admin/users", "security-settings", new Dictionary<string, string> { ["RequireAdminTwoFactor"] = "true" }, Ct))
        {
            Assert.Contains("Güvenlik ayarı kaydedildi.", await saved.Content.ReadAsStringAsync(Ct), StringComparison.Ordinal);
        }

        using var redirected = await adminClient.SendAsync(PageRequest("/"), Ct);
        Assert.Equal(HttpStatusCode.Redirect, redirected.StatusCode);
        Assert.Equal("/account/two-factor", redirected.Headers.Location!.OriginalString);
        Assert.Equal(HttpStatusCode.Forbidden, (await adminClient.GetAsync($"/api/img/{Guid.CreateVersion7()}/poster", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await adminClient.SendAsync(PageRequest("/account/two-factor"), Ct)).StatusCode);
        using (var regular = ClientFor(factory, user))
        {
            Assert.Equal(HttpStatusCode.OK, (await regular.SendAsync(PageRequest("/"), Ct)).StatusCode);
        }

        await EnableAsync(factory, admin);
        Assert.Equal(HttpStatusCode.OK, (await adminClient.SendAsync(PageRequest("/"), Ct)).StatusCode);
    }

    [Fact]
    public async Task Administrator_resets_a_users_two_factor()
    {
        using var factory = new MediaManagerWebFactory();
        var user = await factory.CreateUserAsync("ayse", AppRoles.User);
        await EnableAsync(factory, user);
        using var admin = ClientFor(factory, null);

        Assert.Contains("Açık", await admin.GetStringAsync("/admin/users", Ct), StringComparison.Ordinal);
        using var reset = await HtmlForms.SubmitAsync(admin, $"/admin/users/{user}", "reset-2fa", new Dictionary<string, string>(), Ct);

        Assert.Contains("İki adımlı doğrulama sıfırlandı.", await reset.Content.ReadAsStringAsync(Ct), StringComparison.Ordinal);
        await using var scope = factory.Services.CreateAsyncScope();
        Assert.False((await scope.ServiceProvider.GetRequiredService<ITwoFactorAccounts>().GetStatusAsync(user, Ct)).Enabled);
        Assert.True(await scope.ServiceProvider.GetRequiredService<MediaDbContext>().AuditLog
            .AnyAsync(a => a.Action == AuditActions.UserTwoFactorReset && a.TargetId == user.ToString(), Ct));
    }

    [Fact]
    public async Task Deleting_a_user_needs_confirmation_and_stays_within_the_management_scope()
    {
        using var factory = new MediaManagerWebFactory();
        var user = await factory.CreateUserAsync("ayse", AppRoles.User);
        var familyAdmin = await factory.CreateUserAsync("anne", AppRoles.FamilyAdmin);
        using var admin = ClientFor(factory, null);
        using var family = ClientFor(factory, familyAdmin);

        using (var unconfirmed = await HtmlForms.SubmitAsync(admin, $"/admin/users/{user}", "delete-user", new Dictionary<string, string>(), Ct))
        {
            Assert.Contains("Silmek için onay kutusunu işaretleyin.", await unconfirmed.Content.ReadAsStringAsync(Ct), StringComparison.Ordinal);
        }

        using (var outOfScope = await family.PostAsync($"/admin/users/{user}", new FormUrlEncodedContent([]), Ct))
        {
            Assert.NotEqual(HttpStatusCode.Redirect, outOfScope.StatusCode);
        }

        Assert.True(await UserExistsAsync(factory, user));

        using var deleted = await HtmlForms.SubmitAsync(admin, $"/admin/users/{user}", "delete-user", new Dictionary<string, string> { ["ConfirmDelete"] = "true" }, Ct);

        Assert.Equal(HttpStatusCode.Redirect, deleted.StatusCode);
        Assert.Contains("admin/users?deleted=true", deleted.Headers.Location!.ToString(), StringComparison.Ordinal);
        Assert.False(await UserExistsAsync(factory, user));
        Assert.Contains("Hesap silindi.", await admin.GetStringAsync("/admin/users?deleted=true", Ct), StringComparison.Ordinal);
        await using var scope = factory.Services.CreateAsyncScope();
        Assert.True(await scope.ServiceProvider.GetRequiredService<MediaDbContext>().AuditLog
            .AnyAsync(a => a.Action == AuditActions.UserDeleted && a.TargetId == user.ToString(), Ct));
    }

    [Fact]
    public async Task Deleting_a_user_requires_recent_authentication()
    {
        var clock = new FixedTimeProvider(DateTimeOffset.UtcNow);
        using var factory = new MediaManagerWebFactory()
            .WithRealAuthentication()
            .WithServices(services => services.AddSingleton<TimeProvider>(clock));
        var user = await factory.CreateUserAsync("ayse", AppRoles.User);
        using var admin = factory.CreateClient(MediaManagerWebFactory.NoRedirect());
        using (await SignInAsync(admin, MediaManagerWebFactory.TestUserName, MediaManagerWebFactory.TestPassword))
        {
        }

        clock.Now = clock.Now.AddMinutes(11);
        using var response = await HtmlForms.SubmitAsync(admin, $"/admin/users/{user}", "delete-user", new Dictionary<string, string> { ["ConfirmDelete"] = "true" }, Ct);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Contains("account/reauth", response.Headers.Location!.ToString(), StringComparison.Ordinal);
        Assert.True(await UserExistsAsync(factory, user));
    }

    private static async Task<string> SetupKeyAsync(HttpClient client)
    {
        var match = KeyPattern().Match(await client.GetStringAsync("/account/two-factor", Ct));
        Assert.True(match.Success, "Kurulum anahtarı sayfada bulunamadı.");
        return match.Groups["value"].Value;
    }

    private static Task<HttpResponseMessage> EnableAsync(HttpClient client, string code) =>
        HtmlForms.SubmitAsync(client, "/account/two-factor", "enable-2fa", new Dictionary<string, string> { ["Form.Code"] = code }, Ct);

    private static Task<HttpResponseMessage> SecondStepAsync(HttpClient client, string code, bool recovery = false, bool remember = false)
    {
        var fields = new Dictionary<string, string> { ["Form.Code"] = code };
        if (recovery)
        {
            fields["Form.IsRecoveryCode"] = "true";
        }

        if (remember)
        {
            fields["Form.RememberDevice"] = "true";
        }

        return HtmlForms.SubmitAsync(client, "/account/login/2fa", "login-2fa", fields, Ct);
    }

    private static Task<HttpResponseMessage> ReauthenticateAsync(HttpClient client, string returnUrl, string password) =>
        HtmlForms.SubmitAsync(client, $"/account/reauth?ReturnUrl={Uri.EscapeDataString(returnUrl)}", "reauthenticate",
            new Dictionary<string, string> { ["Form.Password"] = password }, Ct);

    private static async Task SignOutAsync(HttpClient client)
    {
        using (await HtmlForms.PostAsync(client, "/account/sessions", "/account/logout", new Dictionary<string, string>(), Ct))
        {
        }
    }

    /// <summary>Test kullanıcısının 2FA'sını doğrudan açar ve anahtarı döndürür.</summary>
    private static Task<string> EnableForTesterAsync(MediaManagerWebFactory factory)
    {
        _ = factory.Services; // host ve test kullanıcısı ilk erişimde oluşur
        return EnableAsync(factory, factory.TestUserId);
    }

    private static async Task<string> EnableAsync(MediaManagerWebFactory factory, Guid userId)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var twoFactor = scope.ServiceProvider.GetRequiredService<ITwoFactorAccounts>();
        var key = await twoFactor.GetOrCreateSetupKeyAsync(userId, Ct);
        Assert.True(await twoFactor.EnableAsync(userId, Totp.Compute(key, DateTimeOffset.UtcNow), Ct));
        return key;
    }

    private static async Task<bool> UserExistsAsync(MediaManagerWebFactory factory, Guid userId)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>().FindByIdAsync(userId.ToString()) is not null;
    }

    private static List<string> RecoveryCodes(string html)
    {
        var list = RecoveryListPattern().Match(html);
        Assert.True(list.Success, "Kurtarma kodları sayfada bulunamadı.");
        return ItemPattern().Matches(list.Value).Select(m => m.Groups["code"].Value.Trim()).ToList();
    }

    [GeneratedRegex("data-mm-authenticator-key>(?<value>[^<]+)<")]
    private static partial Regex KeyPattern();

    [GeneratedRegex("data-mm-recovery-codes>.*?</ul>", RegexOptions.Singleline)]
    private static partial Regex RecoveryListPattern();

    [GeneratedRegex("<li>(?<code>[^<]+)</li>")]
    private static partial Regex ItemPattern();
}
