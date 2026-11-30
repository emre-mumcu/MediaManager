using System.Net;
using System.Text.RegularExpressions;
using MediaManager.Application.Users;
using MediaManager.Domain.Accounts;
using MediaManager.Infrastructure.Identity;
using MediaManager.Infrastructure.Persistence;
using MediaManager.Web.Tests.Infrastructure;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace MediaManager.Web.Tests.Integration;

/// <summary>Davet kodları ve davetle kayıt (İB 5.5; P0 §5; Architecture §5.6).</summary>
public sealed partial class InvitationTests
{
    private const string Password = "yeni-hesap-parolasi";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Invitation_creates_an_account_with_the_preassigned_access_once()
    {
        using var factory = new MediaManagerWebFactory();
        var cartoons = await factory.CreateLibraryAsync("Çizgi Filmler", @"D:\Cizgi");
        using var admin = UserManagementTests.ClientFor(factory, null);

        var code = await CreateInvitationAsync(admin, AppRoles.Child, [cartoons], maxAge: 7);
        Assert.Contains("Çizgi Filmler", await admin.GetStringAsync("/admin/invitations", Ct), StringComparison.Ordinal);
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var stored = await scope.ServiceProvider.GetRequiredService<MediaDbContext>().Invitations.SingleAsync(Ct);
            Assert.Equal(SecretCodes.HashInvitationCode(code), stored.CodeHash);
            Assert.DoesNotContain(code.Replace("-", string.Empty, StringComparison.Ordinal), stored.CodeHash, StringComparison.OrdinalIgnoreCase);
        }

        // Kod küçük harfle ve tiresiz yazılabilir.
        var typed = code.Replace("-", string.Empty, StringComparison.Ordinal).ToLowerInvariant();
        using var registered = await RegisterAsync(factory, typed, "cocuk");
        Assert.Contains("Hesabınız oluşturuldu.", await registered.Content.ReadAsStringAsync(Ct), StringComparison.Ordinal);

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var user = (await users.FindByNameAsync("cocuk"))!;
            Assert.True(await users.IsInRoleAsync(user, AppRoles.Child));
            Assert.Equal((7, false), (user.MaxContentRatingAge, user.MustChangePassword));
            var db = scope.ServiceProvider.GetRequiredService<MediaDbContext>();
            Assert.Equal([cartoons], await db.UserLibraryAccess.Where(a => a.UserId == user.Id).Select(a => a.LibraryId).ToListAsync(Ct));
            Assert.Equal(user.Id, (await db.Invitations.SingleAsync(Ct)).UsedByUserId);
        }

        Assert.Contains("Bekleyen davet yok.", await admin.GetStringAsync("/admin/invitations", Ct), StringComparison.Ordinal);
        using var reused = await RegisterAsync(factory, code, "ikinci");
        Assert.Contains("Davet kodu geçersiz, kullanılmış veya süresi dolmuş.", await reused.Content.ReadAsStringAsync(Ct), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Family_admin_invitation_links_the_new_account_and_cannot_grant_admin_roles()
    {
        using var factory = new MediaManagerWebFactory();
        var familyAdmin = await factory.CreateUserAsync("anne", AppRoles.FamilyAdmin);
        using var client = UserManagementTests.ClientFor(factory, familyAdmin);

        using (var forbidden = await HtmlForms.SubmitAsync(client, "/admin/invitations", "create-invitation", UserManagementTests.AccessFields(AppRoles.Admin, []), Ct))
        {
            Assert.Contains("Bu rolü atayamazsınız.", await forbidden.Content.ReadAsStringAsync(Ct), StringComparison.Ordinal);
        }

        var code = await CreateInvitationAsync(client, AppRoles.User, []);
        using (await RegisterAsync(factory, code, "ogul"))
        {
        }

        await using var scope = factory.Services.CreateAsyncScope();
        var user = (await scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>().FindByNameAsync("ogul"))!;
        Assert.Equal(familyAdmin, user.ManagedByUserId);
    }

    [Fact]
    public async Task Revoked_and_expired_codes_are_rejected()
    {
        using var factory = new MediaManagerWebFactory();
        using var admin = UserManagementTests.ClientFor(factory, null);
        var code = await CreateInvitationAsync(admin, AppRoles.User, []);
        Guid id;
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MediaDbContext>();
            id = (await db.Invitations.SingleAsync(Ct)).Id;
            db.Invitations.Add(Invitation.Create(SecretCodes.HashInvitationCode("AAAA-BBBB-CCCC"), AppRoles.User, factory.TestUserId, null, [], null, false,
                DateTime.UtcNow.AddDays(-8), Invitation.DefaultLifetime));
            await db.SaveChangesAsync(Ct);
        }

        using (var revoke = await HtmlForms.SubmitAsync(admin, "/admin/invitations", "revoke-invitation",
                   new Dictionary<string, string> { ["InvitationId"] = id.ToString() }, Ct))
        {
            Assert.Contains("Davet iptal edildi.", await revoke.Content.ReadAsStringAsync(Ct), StringComparison.Ordinal);
        }

        foreach (var rejected in new[] { code, "AAAA-BBBB-CCCC", "ZZZZ-ZZZZ-ZZZZ" })
        {
            using var response = await RegisterAsync(factory, rejected, "deneme");
            Assert.Contains("Davet kodu geçersiz, kullanılmış veya süresi dolmuş.", await response.Content.ReadAsStringAsync(Ct), StringComparison.Ordinal);
        }

        await using var check = factory.Services.CreateAsyncScope();
        Assert.False(await check.ServiceProvider.GetRequiredService<MediaDbContext>().Users.AnyAsync(u => u.UserName == "deneme", Ct));
    }

    [Fact]
    public async Task Failed_registration_does_not_use_up_the_code()
    {
        using var factory = new MediaManagerWebFactory();
        using var admin = UserManagementTests.ClientFor(factory, null);
        var code = await CreateInvitationAsync(admin, AppRoles.User, []);

        using (var mismatch = await RegisterAsync(factory, code, "ali", confirm: "baska-bir-parola"))
        {
            Assert.Contains("Yeni parolalar eşleşmiyor.", await mismatch.Content.ReadAsStringAsync(Ct), StringComparison.Ordinal);
        }

        using (var taken = await RegisterAsync(factory, code, MediaManagerWebFactory.TestUserName))
        {
            Assert.Contains("Bu kullanıcı adı", await taken.Content.ReadAsStringAsync(Ct), StringComparison.Ordinal);
        }

        using var success = await RegisterAsync(factory, code, "ali");
        Assert.Contains("Hesabınız oluşturuldu.", await success.Content.ReadAsStringAsync(Ct), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Register_page_is_public_and_submissions_are_rate_limited()
    {
        using var factory = new MediaManagerWebFactory();
        using var anonymous = Anonymous(factory);

        Assert.Equal(HttpStatusCode.OK, (await anonymous.GetAsync("/account/register", Ct)).StatusCode);
        Assert.Contains("account/register", await anonymous.GetStringAsync("/account/login", Ct), StringComparison.Ordinal);

        HttpStatusCode last = default;
        for (var i = 0; i < 11; i++)
        {
            using var response = await RegisterAsync(factory, "ZZZZ-ZZZZ-ZZZZ", $"deneme{i}", client: anonymous);
            last = response.StatusCode;
        }

        Assert.Equal(HttpStatusCode.TooManyRequests, last);
    }

    private static async Task<string> CreateInvitationAsync(HttpClient client, string role, IReadOnlyList<Guid> libraries, int? maxAge = null)
    {
        using var response = await HtmlForms.SubmitAsync(client, "/admin/invitations", "create-invitation", UserManagementTests.AccessFields(role, libraries, maxAge), Ct);
        var match = CodePattern().Match(await response.Content.ReadAsStringAsync(Ct));
        Assert.True(match.Success, "Davet kodu sayfada bulunamadı.");
        return match.Groups["value"].Value;
    }

    private static async Task<HttpResponseMessage> RegisterAsync(
        MediaManagerWebFactory factory, string code, string userName, string confirm = Password, HttpClient? client = null)
    {
        using var own = client is null ? Anonymous(factory) : null;
        return await HtmlForms.SubmitAsync(client ?? own!, "/account/register", "register", new Dictionary<string, string>
        {
            ["Form.Code"] = code,
            ["Form.UserName"] = userName,
            ["Form.DisplayName"] = userName,
            ["Form.Password"] = Password,
            ["Form.Confirm"] = confirm,
        }, Ct);
    }

    private static HttpClient Anonymous(MediaManagerWebFactory factory)
    {
        var client = factory.CreateClient(MediaManagerWebFactory.NoRedirect());
        client.DefaultRequestHeaders.Add(MediaManagerWebFactory.AnonymousHeader, "1");
        return client;
    }

    [GeneratedRegex("data-mm-invitation-code>(?<value>[^<]+)<")]
    private static partial Regex CodePattern();
}
