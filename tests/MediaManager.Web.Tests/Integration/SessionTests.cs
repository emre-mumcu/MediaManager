using System.Net;
using MediaManager.Infrastructure.Identity;
using MediaManager.Infrastructure.Persistence;
using MediaManager.Testing;
using MediaManager.Web.Tests.Infrastructure;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace MediaManager.Web.Tests.Integration;

/// <summary>
/// Sunucu tarafı oturumlar, oturum kapatma, parola değişimi ve zorunlu parola değişikliği (İB 5.3b; ADR-0014;
/// Phase 5 kabul kriteri 7). Gerçek kimlik çereziyle çalışır.
/// </summary>
public sealed class SessionTests
{
    private const string NewPassword = "yeni-parola-456";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Sign_in_creates_a_session_and_a_device_cookie()
    {
        using var factory = new MediaManagerWebFactory().WithRealAuthentication();
        using var client = factory.CreateClient(MediaManagerWebFactory.NoRedirect());

        using var login = await SignInAsync(client);

        Assert.Contains(login.Headers.GetValues("Set-Cookie"), c => c.StartsWith("mm.device=", StringComparison.Ordinal));
        using var page = await client.SendAsync(PageRequest("/account/sessions"), Ct);
        var html = await page.Content.ReadAsStringAsync(Ct);
        Assert.Equal(HttpStatusCode.OK, page.StatusCode);
        Assert.Contains("Bu oturum", html, StringComparison.Ordinal);

        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<MediaDbContext>();
        Assert.Equal(1, await db.UserSessions.CountAsync(s => s.UserId == factory.TestUserId && s.RevokedAt == null, Ct));
    }

    [Fact]
    public async Task Revoking_another_session_signs_that_browser_out()
    {
        using var factory = new MediaManagerWebFactory().WithRealAuthentication();
        using var laptop = factory.CreateClient(MediaManagerWebFactory.NoRedirect());
        using var phone = factory.CreateClient(MediaManagerWebFactory.NoRedirect());
        using (await SignInAsync(laptop))
        using (await SignInAsync(phone))
        {
        }

        Assert.Equal(HttpStatusCode.OK, (await phone.SendAsync(PageRequest("/libraries"), Ct)).StatusCode);
        var phoneSession = await OtherSessionIdAsync(factory, laptop);

        using var revoke = await HtmlForms.SubmitAsync(laptop, "/account/sessions", "revoke-session",
            new Dictionary<string, string> { ["SessionId"] = phoneSession.ToString() }, Ct);

        Assert.Contains("Oturum kapatıldı.", await revoke.Content.ReadAsStringAsync(Ct), StringComparison.Ordinal);
        using var phoneAfter = await phone.SendAsync(PageRequest("/libraries"), Ct);
        Assert.Equal(HttpStatusCode.Redirect, phoneAfter.StatusCode);
        Assert.StartsWith("/account/login", phoneAfter.Headers.Location!.AbsolutePath, StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.OK, (await laptop.SendAsync(PageRequest("/libraries"), Ct)).StatusCode);
    }

    [Fact]
    public async Task Sign_out_revokes_the_session_record()
    {
        using var factory = new MediaManagerWebFactory().WithRealAuthentication();
        using var client = factory.CreateClient(MediaManagerWebFactory.NoRedirect());
        using (await SignInAsync(client))
        {
        }

        using (await HtmlForms.PostAsync(client, "/libraries", "/account/logout", new Dictionary<string, string>(), Ct))
        {
        }

        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<MediaDbContext>();
        Assert.True(await db.UserSessions.AllAsync(s => s.RevokedAt != null, Ct));
    }

    [Fact]
    public async Task Security_stamp_revalidation_keeps_the_session()
    {
        // Doğrulayıcının saati 2 dakika ileride: ilk istekte security stamp yeniden doğrulanır ve principal yeniden üretilir.
        // Oturum kimliği korunmazsa kullanıcı her dakika oturumdan düşerdi.
        var clock = new FixedTimeProvider(DateTimeOffset.UtcNow.AddMinutes(2));
        using var factory = new MediaManagerWebFactory()
            .WithRealAuthentication()
            .WithServices(services => services.PostConfigure<SecurityStampValidatorOptions>(options => options.TimeProvider = clock));
        using var client = factory.CreateClient(MediaManagerWebFactory.NoRedirect());
        using (await SignInAsync(client))
        {
        }

        using var first = await client.SendAsync(PageRequest("/libraries"), Ct);
        clock.Now = clock.Now.AddMinutes(2);
        using var second = await client.SendAsync(PageRequest("/libraries"), Ct);

        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        Assert.Equal(HttpStatusCode.OK, second.StatusCode);
    }

    [Fact]
    public async Task Changing_the_password_signs_out_other_sessions_and_keeps_this_one()
    {
        using var factory = new MediaManagerWebFactory().WithRealAuthentication();
        using var laptop = factory.CreateClient(MediaManagerWebFactory.NoRedirect());
        using var phone = factory.CreateClient(MediaManagerWebFactory.NoRedirect());
        using (await SignInAsync(laptop))
        using (await SignInAsync(phone))
        {
        }

        using var wrong = await ChangePasswordAsync(laptop, "yanlis-parola-xyz", NewPassword, NewPassword);
        using var mismatch = await ChangePasswordAsync(laptop, MediaManagerWebFactory.TestPassword, NewPassword, "baska-parola-789");
        using var changed = await ChangePasswordAsync(laptop, MediaManagerWebFactory.TestPassword, NewPassword, NewPassword);

        Assert.Contains("Mevcut parola hatalı.", await wrong.Content.ReadAsStringAsync(Ct), StringComparison.Ordinal);
        Assert.Contains("Yeni parolalar eşleşmiyor.", await mismatch.Content.ReadAsStringAsync(Ct), StringComparison.Ordinal);
        var changedHtml = await changed.Content.ReadAsStringAsync(Ct);
        Assert.Contains("Parolanız değiştirildi.", changedHtml, StringComparison.Ordinal);
        Assert.DoesNotContain(NewPassword, changedHtml, StringComparison.Ordinal);

        Assert.Equal(HttpStatusCode.OK, (await laptop.SendAsync(PageRequest("/libraries"), Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, (await phone.SendAsync(PageRequest("/libraries"), Ct)).StatusCode);

        using var fresh = factory.CreateClient(MediaManagerWebFactory.NoRedirect());
        using var oldPassword = await SignInAsync(fresh);
        using var newPassword = await SignInAsync(fresh, NewPassword);
        Assert.Equal(HttpStatusCode.OK, oldPassword.StatusCode); // hata mesajıyla aynı sayfa
        Assert.Equal(HttpStatusCode.Redirect, newPassword.StatusCode);
    }

    [Fact]
    public async Task Temporary_password_forces_a_change_before_anything_else()
    {
        using var factory = new MediaManagerWebFactory().WithRealAuthentication();
        using var client = factory.CreateClient(MediaManagerWebFactory.NoRedirect());
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var user = (await users.FindByIdAsync(factory.TestUserId.ToString()))!;
            user.MustChangePassword = true;
            await users.UpdateAsync(user);
        }

        using (await SignInAsync(client))
        {
        }

        using var page = await client.SendAsync(PageRequest("/libraries"), Ct);
        Assert.Equal(HttpStatusCode.Redirect, page.StatusCode);
        Assert.Equal("/account/password", page.Headers.Location!.OriginalString);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync($"/api/img/{Guid.CreateVersion7()}/poster", Ct)).StatusCode);
        using var form = await client.SendAsync(PageRequest("/account/password"), Ct);
        Assert.Contains("parolanızı değiştirmeniz gerekiyor", await form.Content.ReadAsStringAsync(Ct), StringComparison.Ordinal);

        using var changed = await ChangePasswordAsync(client, MediaManagerWebFactory.TestPassword, NewPassword, NewPassword);

        Assert.Equal(HttpStatusCode.Redirect, changed.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.SendAsync(PageRequest("/libraries"), Ct)).StatusCode);
        await using var check = factory.Services.CreateAsyncScope();
        Assert.False((await check.ServiceProvider.GetRequiredService<MediaDbContext>().Users.SingleAsync(u => u.Id == factory.TestUserId, Ct)).MustChangePassword);
    }

    private static Task<HttpResponseMessage> SignInAsync(HttpClient client, string password = MediaManagerWebFactory.TestPassword) =>
        HtmlForms.SubmitAsync(client, "/account/login", "login", new Dictionary<string, string>
        {
            ["Form.UserName"] = MediaManagerWebFactory.TestUserName,
            ["Form.Password"] = password,
        }, Ct);

    private static Task<HttpResponseMessage> ChangePasswordAsync(HttpClient client, string current, string next, string confirm) =>
        HtmlForms.SubmitAsync(client, "/account/password", "change-password", new Dictionary<string, string>
        {
            ["Form.Current"] = current,
            ["Form.New"] = next,
            ["Form.Confirm"] = confirm,
        }, Ct);

    /// <summary>Oturumlar sayfasında kapatma düğmesi olan (geçerli olmayan) oturumun kimliği.</summary>
    private static async Task<Guid> OtherSessionIdAsync(MediaManagerWebFactory factory, HttpClient client)
    {
        var html = await (await client.SendAsync(PageRequest("/account/sessions"), Ct)).Content.ReadAsStringAsync(Ct);
        var match = System.Text.RegularExpressions.Regex.Match(html, "name=\"SessionId\" value=\"(?<id>[0-9a-f-]{36})\"");
        Assert.True(match.Success, "Kapatılabilir oturum bulunamadı.");
        await using var scope = factory.Services.CreateAsyncScope();
        return Guid.Parse(match.Groups["id"].Value);
    }

    private static HttpRequestMessage PageRequest(string url)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Accept.ParseAdd("text/html");
        return request;
    }
}
