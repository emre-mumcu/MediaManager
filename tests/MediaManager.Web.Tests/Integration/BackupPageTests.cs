using System.Net;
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
}
