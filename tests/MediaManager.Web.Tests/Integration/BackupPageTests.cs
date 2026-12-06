using System.Net;
using MediaManager.Application.Backup;
using MediaManager.Application.Users;
using MediaManager.Domain.Operations;
using MediaManager.Infrastructure.Persistence;
using MediaManager.Web.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace MediaManager.Web.Tests.Integration;

/// <summary>Yedekleme sayfası (İB 10.4): "Yedek al" arka plan işi oluşturur; geçersiz ayar kaydedilmez.</summary>
public sealed class BackupPageTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Backup_now_queues_a_job_and_invalid_settings_are_rejected()
    {
        using var factory = new MediaManagerWebFactory();
        using var client = factory.CreateClient(MediaManagerWebFactory.NoRedirect());
        var admin = await factory.CreateUserAsync("yonetici", AppRoles.Admin);
        client.DefaultRequestHeaders.Add(MediaManagerWebFactory.UserHeader, admin.ToString());

        using (var response = await HtmlForms.SubmitAsync(client, "/admin/backup", "backup-now", new Dictionary<string, string>(), Ct))
        {
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.Contains("Yedek kuyruğa alındı", await response.Content.ReadAsStringAsync(Ct), StringComparison.Ordinal);
        }

        using (var response = await HtmlForms.SubmitAsync(client, "/admin/backup", "backup-settings", new Dictionary<string, string>
        {
            ["SettingsForm.Directory"] = "Yedekler",
            ["SettingsForm.KeepCount"] = "7",
            ["SettingsForm.IntervalHours"] = "24",
        }, Ct))
        {
            Assert.Contains("Yedek dizini tam bir yol olmalı", await response.Content.ReadAsStringAsync(Ct), StringComparison.Ordinal);
        }

        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<MediaDbContext>();
        var job = await db.BackgroundJobs.SingleAsync(j => j.Kind == JobKind.Backup, Ct);
        Assert.Equal(admin, job.RequestedByUserId);
        Assert.False(await db.ServerSettings.AnyAsync(s => s.Key == "MediaManager:Backup", Ct));
    }

    /// <summary>İB 10.5: geri yükleme bölümü yalnızca SuperAdmin'e gösterilir; bakım modunda bütün sayfalar 503 bakım sayfası döner.</summary>
    [Fact]
    public async Task Restore_is_offered_only_to_super_admins_and_maintenance_mode_blocks_requests()
    {
        using var factory = new MediaManagerWebFactory();
        using var client = factory.CreateClient(MediaManagerWebFactory.NoRedirect());
        var superAdmin = await factory.CreateUserAsync("kurucu", AppRoles.SuperAdmin);
        var admin = await factory.CreateUserAsync("yonetici", AppRoles.Admin);

        Assert.Contains("id=\"backup-restore\"", await GetStringAsync(client, "/admin/backup", superAdmin), StringComparison.Ordinal);
        Assert.DoesNotContain("id=\"backup-restore\"", await GetStringAsync(client, "/admin/backup", admin), StringComparison.Ordinal);

        var maintenance = factory.Services.GetRequiredService<IMaintenanceMode>();
        maintenance.Enter();
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, "/");
            request.Headers.Add(MediaManagerWebFactory.UserHeader, superAdmin.ToString());
            using var response = await client.SendAsync(request, Ct);
            Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
            Assert.Contains("Bakım çalışması", await response.Content.ReadAsStringAsync(Ct), StringComparison.Ordinal);
        }
        finally
        {
            maintenance.Exit();
        }

        Assert.Contains("id=\"backup-restore\"", await GetStringAsync(client, "/admin/backup", superAdmin), StringComparison.Ordinal);
    }

    private static async Task<string> GetStringAsync(HttpClient client, string url, Guid userId)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Add(MediaManagerWebFactory.UserHeader, userId.ToString());
        using var response = await client.SendAsync(request, Ct);
        return await response.Content.ReadAsStringAsync(Ct);
    }
}
