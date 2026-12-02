using System.Net;
using System.Text.RegularExpressions;
using MediaManager.Application.Audit;
using MediaManager.Application.Users;
using MediaManager.Infrastructure.Identity;
using MediaManager.Infrastructure.Persistence;
using MediaManager.Web.Tests.Infrastructure;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace MediaManager.Web.Tests.Integration;

/// <summary>
/// Kullanıcı yönetimi ekranları (İB 5.5; P0 §5; Architecture §5.5 yetki tablosu, karar K2; Phase 5 kabul kriteri 5).
/// İstekler <see cref="MediaManagerWebFactory.UserHeader"/> ile farklı roller adına yapılır; oturum davranışını sınayan
/// testler gerçek kimlik çerezini kullanır.
/// </summary>
public sealed partial class UserManagementTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Only_administrators_and_family_administrators_open_user_management()
    {
        using var factory = new MediaManagerWebFactory();
        var user = await factory.CreateUserAsync("ayse", AppRoles.User);
        var child = await factory.CreateUserAsync("cocuk", AppRoles.Child);
        var familyAdmin = await factory.CreateUserAsync("anne", AppRoles.FamilyAdmin);

        foreach (var url in new[] { "/admin/users", "/admin/users/new", "/admin/invitations", $"/admin/users/{familyAdmin}" })
        {
            Assert.Equal(HttpStatusCode.Forbidden, (await GetAsync(factory, url, user)).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await GetAsync(factory, url, child)).StatusCode);
        }

        Assert.Equal(HttpStatusCode.OK, (await GetAsync(factory, "/admin/users", familyAdmin)).StatusCode);
        Assert.Contains("Bu sayfaya erişiminiz yok", await (await GetAsync(factory, "/admin/users", user)).Content.ReadAsStringAsync(Ct), StringComparison.Ordinal);

        // Menü: kullanıcı yönetimi yalnızca yöneticilere ve aile yöneticisine, kütüphane yönetimi yalnızca yöneticilere.
        var userHome = await (await GetAsync(factory, "/", user)).Content.ReadAsStringAsync(Ct);
        var familyHome = await (await GetAsync(factory, "/", familyAdmin)).Content.ReadAsStringAsync(Ct);
        using var admin = ClientFor(factory, null);
        var adminHome = await (await admin.SendAsync(PageRequest("/"), Ct)).Content.ReadAsStringAsync(Ct);
        Assert.DoesNotContain("href=\"admin/users\"", userHome, StringComparison.Ordinal);
        Assert.Contains("href=\"admin/users\"", familyHome, StringComparison.Ordinal);
        Assert.DoesNotContain("href=\"libraries\"", userHome, StringComparison.Ordinal);
        Assert.DoesNotContain("href=\"libraries\"", familyHome, StringComparison.Ordinal);
        Assert.Contains("href=\"libraries\"", adminHome, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Administrator_creates_a_user_with_access_and_a_one_time_temporary_password()
    {
        using var factory = new MediaManagerWebFactory();
        var cartoons = await factory.CreateLibraryAsync("Çizgi Filmler", @"D:\Cizgi");
        await factory.CreateLibraryAsync("Filmler", @"D:\Filmler");
        using var admin = ClientFor(factory, null);

        using var response = await HtmlForms.SubmitAsync(admin, "/admin/users/new", "create-user", CreateFields("cocuk", "Küçük Ayşe", AppRoles.Child, [cartoons], maxAge: 7), Ct);

        var html = await response.Content.ReadAsStringAsync(Ct);
        Assert.Contains("Küçük Ayşe oluşturuldu.", html, StringComparison.Ordinal);
        var password = TemporaryPassword(html);
        Assert.Equal(SecretCodes.TemporaryPasswordLength, password.Length);

        await using var scope = factory.Services.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var created = (await users.FindByNameAsync("cocuk"))!;
        Assert.True(await users.CheckPasswordAsync(created, password));
        Assert.True(await users.IsInRoleAsync(created, AppRoles.Child));
        Assert.Equal((true, 7, (Guid?)null), (created.MustChangePassword, created.MaxContentRatingAge, created.ManagedByUserId));
        var db = scope.ServiceProvider.GetRequiredService<MediaDbContext>();
        Assert.Equal([cartoons], await db.UserLibraryAccess.Where(a => a.UserId == created.Id).Select(a => a.LibraryId).ToListAsync(Ct));
        Assert.True(await db.AuditLog.AnyAsync(a => a.Action == AuditActions.UserCreated && a.TargetId == created.Id.ToString(), Ct));

        // Parola yalnızca o yanıtta görünür.
        Assert.DoesNotContain(password, await admin.GetStringAsync("/admin/users", Ct), StringComparison.Ordinal);
    }

    [Fact]
    public async Task New_user_signs_in_with_the_temporary_password_and_must_change_it()
    {
        using var factory = new MediaManagerWebFactory().WithRealAuthentication();
        using var admin = factory.CreateClient(MediaManagerWebFactory.NoRedirect());
        using (await SignInAsync(admin, MediaManagerWebFactory.TestUserName, MediaManagerWebFactory.TestPassword))
        {
        }

        using var created = await HtmlForms.SubmitAsync(admin, "/admin/users/new", "create-user", CreateFields("ali", "Ali", AppRoles.User, []), Ct);
        var password = TemporaryPassword(await created.Content.ReadAsStringAsync(Ct));

        using var newcomer = factory.CreateClient(MediaManagerWebFactory.NoRedirect());
        using (var login = await SignInAsync(newcomer, "ali", password))
        {
            Assert.Equal(HttpStatusCode.Redirect, login.StatusCode);
        }

        using var page = await newcomer.SendAsync(PageRequest("/"), Ct);
        Assert.Equal(HttpStatusCode.Redirect, page.StatusCode);
        Assert.Equal("/account/password", page.Headers.Location!.OriginalString);
    }

    [Fact]
    public async Task Family_admin_manages_only_linked_family_members_and_their_own_libraries()
    {
        using var factory = new MediaManagerWebFactory();
        var shared = await factory.CreateLibraryAsync("Aile", @"D:\Aile");
        var adultsOnly = await factory.CreateLibraryAsync("Yetişkin", @"D:\Yetiskin");
        var familyAdmin = await factory.CreateUserAsync("anne", AppRoles.FamilyAdmin, libraryIds: shared);
        var stranger = await factory.CreateUserAsync("komsu", AppRoles.User);
        using var client = ClientFor(factory, familyAdmin);

        using var promoted = await HtmlForms.SubmitAsync(client, "/admin/users/new", "create-user", CreateFields("hile", "Hile", AppRoles.Admin, []), Ct);
        Assert.Contains("Bu rolü atayamazsınız.", await promoted.Content.ReadAsStringAsync(Ct), StringComparison.Ordinal);

        using var created = await HtmlForms.SubmitAsync(client, "/admin/users/new", "create-user", CreateFields("cocuk", "Çocuk", AppRoles.Child, [shared, adultsOnly]), Ct);
        Assert.Contains("Çocuk oluşturuldu.", await created.Content.ReadAsStringAsync(Ct), StringComparison.Ordinal);

        await using var scope = factory.Services.CreateAsyncScope();
        var child = (await scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>().FindByNameAsync("cocuk"))!;
        var db = scope.ServiceProvider.GetRequiredService<MediaDbContext>();
        Assert.Equal(familyAdmin, child.ManagedByUserId);
        Assert.Equal([shared], await db.UserLibraryAccess.Where(a => a.UserId == child.Id).Select(a => a.LibraryId).ToListAsync(Ct));
        Assert.False(await db.Users.AnyAsync(u => u.UserName == "hile", Ct));

        var list = await client.GetStringAsync("/admin/users", Ct);
        Assert.Contains("Çocuk", list, StringComparison.Ordinal);
        Assert.DoesNotContain("komsu", list, StringComparison.Ordinal);
        Assert.DoesNotContain("Yetişkin", await client.GetStringAsync("/admin/users/new", Ct), StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.OK, (await GetAsync(factory, $"/admin/users/{child.Id}", familyAdmin)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await GetAsync(factory, $"/admin/users/{stranger}", familyAdmin)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await GetAsync(factory, $"/admin/users/{familyAdmin}", familyAdmin)).StatusCode);
    }

    [Fact]
    public async Task Family_admin_cannot_remove_access_granted_by_an_administrator()
    {
        using var factory = new MediaManagerWebFactory();
        var shared = await factory.CreateLibraryAsync("Aile", @"D:\Aile");
        var granted = await factory.CreateLibraryAsync("Belgeseller", @"D:\Belgesel");
        var familyAdmin = await factory.CreateUserAsync("anne", AppRoles.FamilyAdmin, libraryIds: shared);
        var child = await factory.CreateUserAsync("cocuk", AppRoles.Child, libraryIds: [shared, granted]);
        await LinkAsync(factory, child, familyAdmin);
        using var client = ClientFor(factory, familyAdmin);

        using var response = await HtmlForms.SubmitAsync(client, $"/admin/users/{child}", "update-user", EditFields("Çocuk", AppRoles.Child, active: true, []), Ct);

        Assert.Contains("Değişiklikler kaydedildi.", await response.Content.ReadAsStringAsync(Ct), StringComparison.Ordinal);
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<MediaDbContext>();
        Assert.Equal([granted], await db.UserLibraryAccess.Where(a => a.UserId == child).Select(a => a.LibraryId).ToListAsync(Ct));
    }

    [Fact]
    public async Task Admin_sees_but_cannot_edit_super_administrators()
    {
        using var factory = new MediaManagerWebFactory();
        var admin = await factory.CreateUserAsync("yonetici", AppRoles.Admin);
        using var client = ClientFor(factory, admin);

        var list = await client.GetStringAsync("/admin/users", Ct);

        Assert.Contains(MediaManagerWebFactory.TestUserName, list, StringComparison.Ordinal);
        Assert.DoesNotContain($"admin/users/{factory.TestUserId}", list, StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.NotFound, (await GetAsync(factory, $"/admin/users/{factory.TestUserId}", admin)).StatusCode);
        Assert.DoesNotContain("value=\"SuperAdmin\"", await client.GetStringAsync("/admin/users/new", Ct), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Editing_changes_role_and_parental_settings_and_keeps_input_on_error()
    {
        using var factory = new MediaManagerWebFactory();
        var user = await factory.CreateUserAsync("ali", AppRoles.User);
        using var admin = ClientFor(factory, null);

        using var invalid = await HtmlForms.SubmitAsync(admin, $"/admin/users/{user}", "update-user", EditFields(" ", AppRoles.Child, active: true, [], maxAge: 13), Ct);
        var invalidHtml = await invalid.Content.ReadAsStringAsync(Ct);
        Assert.Contains("Görünen ad 1–", invalidHtml, StringComparison.Ordinal);
        Assert.Matches("<option value=\"13\" selected", invalidHtml);

        using var saved = await HtmlForms.SubmitAsync(admin, $"/admin/users/{user}", "update-user", EditFields("Ali Veli", AppRoles.Child, active: true, [], maxAge: 13), Ct);

        Assert.Contains("Değişiklikler kaydedildi.", await saved.Content.ReadAsStringAsync(Ct), StringComparison.Ordinal);
        await using var scope = factory.Services.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var account = (await users.FindByIdAsync(user.ToString()))!;
        Assert.Equal(("Ali Veli", 13), (account.DisplayName, account.MaxContentRatingAge));
        Assert.True(await users.IsInRoleAsync(account, AppRoles.Child));
    }

    [Fact]
    public async Task Streaming_permission_and_bitrate_limit_are_saved()
    {
        using var factory = new MediaManagerWebFactory();
        var user = await factory.CreateUserAsync("ali", AppRoles.User);
        using var admin = ClientFor(factory, null);
        var page = await admin.GetStringAsync($"/admin/users/{user}", Ct);
        Assert.Contains("name=\"Form.CanTranscode\" value=\"true\" checked", page, StringComparison.Ordinal);
        Assert.Contains("<option value=\"4000\">4 Mbps</option>", page, StringComparison.Ordinal);

        // Kutu işaretsizse form alanı gönderilmez: dönüştürme kapanır.
        var fields = EditFields("Ali", AppRoles.User, active: true, []);
        fields["Form.MaxBitrate"] = "4000";
        using var saved = await HtmlForms.SubmitAsync(admin, $"/admin/users/{user}", "update-user", fields, Ct);

        Assert.Contains("Değişiklikler kaydedildi.", await saved.Content.ReadAsStringAsync(Ct), StringComparison.Ordinal);
        await using var scope = factory.Services.CreateAsyncScope();
        var account = (await scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>().FindByIdAsync(user.ToString()))!;
        Assert.Equal((false, (int?)4000), (account.CanTranscode, account.MaxStreamingBitrate));
    }

    [Fact]
    public async Task Deactivating_a_user_ends_their_sessions_and_blocks_sign_in()
    {
        using var factory = new MediaManagerWebFactory().WithRealAuthentication();
        var userId = await factory.CreateUserAsync("ali", AppRoles.User);
        using var admin = factory.CreateClient(MediaManagerWebFactory.NoRedirect());
        using var phone = factory.CreateClient(MediaManagerWebFactory.NoRedirect());
        using (await SignInAsync(admin, MediaManagerWebFactory.TestUserName, MediaManagerWebFactory.TestPassword))
        using (await SignInAsync(phone, "ali", MediaManagerWebFactory.TestPassword))
        {
        }

        Assert.Equal(HttpStatusCode.OK, (await phone.SendAsync(PageRequest("/"), Ct)).StatusCode);

        using (await HtmlForms.SubmitAsync(admin, $"/admin/users/{userId}", "update-user", EditFields("Ali", AppRoles.User, active: false, []), Ct))
        {
        }

        using var after = await phone.SendAsync(PageRequest("/"), Ct);
        Assert.Equal(HttpStatusCode.Redirect, after.StatusCode);
        Assert.StartsWith("/account/login", after.Headers.Location!.AbsolutePath, StringComparison.Ordinal);
        using var fresh = factory.CreateClient(MediaManagerWebFactory.NoRedirect());
        using var again = await SignInAsync(fresh, "ali", MediaManagerWebFactory.TestPassword);
        Assert.Equal(HttpStatusCode.OK, again.StatusCode); // giriş sayfası hata mesajıyla döner
    }

    [Fact]
    public async Task Password_reset_issues_a_new_temporary_password_and_ends_sessions()
    {
        using var factory = new MediaManagerWebFactory().WithRealAuthentication();
        await factory.CreateUserAsync("ali", AppRoles.User);
        using var admin = factory.CreateClient(MediaManagerWebFactory.NoRedirect());
        using var phone = factory.CreateClient(MediaManagerWebFactory.NoRedirect());
        using (await SignInAsync(admin, MediaManagerWebFactory.TestUserName, MediaManagerWebFactory.TestPassword))
        using (await SignInAsync(phone, "ali", MediaManagerWebFactory.TestPassword))
        {
        }

        var userId = await UserIdAsync(factory, "ali");
        using var reset = await HtmlForms.SubmitAsync(admin, $"/admin/users/{userId}", "reset-password", new Dictionary<string, string>(), Ct);
        var password = TemporaryPassword(await reset.Content.ReadAsStringAsync(Ct));

        Assert.Equal(HttpStatusCode.Redirect, (await phone.SendAsync(PageRequest("/"), Ct)).StatusCode);
        using var fresh = factory.CreateClient(MediaManagerWebFactory.NoRedirect());
        using (var old = await SignInAsync(fresh, "ali", MediaManagerWebFactory.TestPassword))
        {
            Assert.Equal(HttpStatusCode.OK, old.StatusCode);
        }

        using var withTemporary = await SignInAsync(fresh, "ali", password);
        Assert.Equal(HttpStatusCode.Redirect, withTemporary.StatusCode);
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<MediaDbContext>();
        Assert.True(await db.AuditLog.AnyAsync(a => a.Action == AuditActions.UserPasswordReset && a.UserId == factory.TestUserId, Ct));
    }

    internal static HttpClient ClientFor(MediaManagerWebFactory factory, Guid? userId)
    {
        var client = factory.CreateClient(MediaManagerWebFactory.NoRedirect());
        if (userId is { } id)
        {
            client.DefaultRequestHeaders.Add(MediaManagerWebFactory.UserHeader, id.ToString());
        }

        return client;
    }

    /// <summary>Kütüphane seçimi gönderilen sırayla <c>Form.Libraries[i]</c> alanlarına yazılır.</summary>
    internal static Dictionary<string, string> AccessFields(string role, IReadOnlyList<Guid> libraries, int? maxAge = null)
    {
        var fields = new Dictionary<string, string> { ["Form.Role"] = role, ["Form.MaxAge"] = maxAge?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? string.Empty };
        for (var i = 0; i < libraries.Count; i++)
        {
            fields[$"Form.Libraries[{i}].Id"] = libraries[i].ToString();
            fields[$"Form.Libraries[{i}].Selected"] = "true";
        }

        return fields;
    }

    internal static Task<HttpResponseMessage> SignInAsync(HttpClient client, string userName, string password) =>
        HtmlForms.SubmitAsync(client, "/account/login", "login", new Dictionary<string, string>
        {
            ["Form.UserName"] = userName,
            ["Form.Password"] = password,
        }, Ct);

    internal static HttpRequestMessage PageRequest(string url)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Accept.ParseAdd("text/html");
        return request;
    }

    private static Dictionary<string, string> CreateFields(string userName, string displayName, string role, IReadOnlyList<Guid> libraries, int? maxAge = null)
    {
        var fields = AccessFields(role, libraries, maxAge);
        fields["Form.UserName"] = userName;
        fields["Form.DisplayName"] = displayName;
        return fields;
    }

    private static Dictionary<string, string> EditFields(string displayName, string role, bool active, IReadOnlyList<Guid> libraries, int? maxAge = null)
    {
        var fields = AccessFields(role, libraries, maxAge);
        fields["Form.DisplayName"] = displayName;
        if (active)
        {
            fields["Form.IsActive"] = "true";
        }

        return fields;
    }

    private static async Task<HttpResponseMessage> GetAsync(MediaManagerWebFactory factory, string url, Guid userId)
    {
        using var client = ClientFor(factory, userId);
        return await client.SendAsync(PageRequest(url), Ct);
    }

    private static string TemporaryPassword(string html)
    {
        var match = TemporaryPasswordPattern().Match(html);
        Assert.True(match.Success, "Geçici parola sayfada bulunamadı.");
        return match.Groups["value"].Value;
    }

    private static async Task LinkAsync(MediaManagerWebFactory factory, Guid userId, Guid managerId)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var user = (await users.FindByIdAsync(userId.ToString()))!;
        user.ManagedByUserId = managerId;
        await users.UpdateAsync(user);
    }

    private static async Task<Guid> UserIdAsync(MediaManagerWebFactory factory, string userName)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        return (await scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>().FindByNameAsync(userName))!.Id;
    }

    [GeneratedRegex("data-mm-temporary-password>(?<value>[^<]+)<")]
    private static partial Regex TemporaryPasswordPattern();
}
