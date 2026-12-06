using System.Net;
using MediaManager.Application.Users;
using MediaManager.Domain.Operations;
using MediaManager.Infrastructure.Persistence;
using MediaManager.Web.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace MediaManager.Web.Tests.Integration;

/// <summary>Bildirim zili ve sayfası (İB 9.3): zil her sayfada okunmamış sayısıyla çizilir; metin kullanıcının dilinde üretilir.</summary>
public sealed class NotificationPageTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Bell_shows_unread_count_and_the_page_marks_all_as_read()
    {
        using var factory = new MediaManagerWebFactory();
        using var client = factory.CreateClient(MediaManagerWebFactory.NoRedirect());
        var user = await factory.CreateUserAsync("ayse", AppRoles.User);
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MediaDbContext>();
            db.Notifications.Add(Notification.Create(user, NotificationType.NewDeviceSignIn, "Notification.NewDeviceSignIn",
                "[\"Telefon\",\"192.168.1.9\"]", "account/sessions", DateTime.UtcNow));
            await db.SaveChangesAsync(Ct);
        }

        client.DefaultRequestHeaders.Add(MediaManagerWebFactory.UserHeader, user.ToString());

        var home = await client.GetStringAsync("/", Ct);
        Assert.Contains("Bildirimler (1 okunmamış)", home, StringComparison.Ordinal);

        var page = await client.GetStringAsync("/notifications", Ct);
        Assert.Contains("Hesabınıza yeni bir cihazdan giriş yapıldı: Telefon (192.168.1.9).", page, StringComparison.Ordinal);

        using (var response = await HtmlForms.SubmitAsync(client, "/notifications", "mark-all-read", new Dictionary<string, string>(), Ct))
        {
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MediaDbContext>();
            Assert.False(await db.Notifications.AnyAsync(n => n.UserId == user && n.ReadAt == null, Ct));
        }

        Assert.DoesNotContain("okunmamış", await client.GetStringAsync("/", Ct), StringComparison.Ordinal);
    }

    /// <summary>Zilin circuit bağlantısı (ADR-0023) yalnızca oturum açmış kullanıcıya açılır.</summary>
    [Fact]
    public async Task Interactive_circuit_endpoint_requires_a_signed_in_user()
    {
        using var factory = new MediaManagerWebFactory();
        using var client = factory.CreateClient(MediaManagerWebFactory.NoRedirect());
        var user = await factory.CreateUserAsync("ayse", AppRoles.User);

        using (var anonymousRequest = new HttpRequestMessage(HttpMethod.Post, "/_blazor/negotiate?negotiateVersion=1"))
        {
            anonymousRequest.Headers.Add(MediaManagerWebFactory.AnonymousHeader, "1");
            using var anonymous = await client.SendAsync(anonymousRequest, Ct);
            Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);
        }

        using var request = new HttpRequestMessage(HttpMethod.Post, "/_blazor/negotiate?negotiateVersion=1");
        request.Headers.Add(MediaManagerWebFactory.UserHeader, user.ToString());
        using var response = await client.SendAsync(request, Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("connectionToken", await response.Content.ReadAsStringAsync(Ct), StringComparison.Ordinal);
    }
}
