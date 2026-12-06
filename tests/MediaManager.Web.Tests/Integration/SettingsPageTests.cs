using System.Net;
using MediaManager.Application.Audit;
using MediaManager.Application.Playback;
using MediaManager.Application.Users;
using MediaManager.Infrastructure.Persistence;
using MediaManager.Infrastructure.Streaming;
using MediaManager.Web.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace MediaManager.Web.Tests.Integration;

/// <summary>Sunucu ayarları ekranı (İB 10.2): kayıt hemen geçerli olur, audit kaydı yazılır, geçersiz değer reddedilir.</summary>
public sealed class SettingsPageTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Saved_settings_take_effect_immediately_and_are_audited()
    {
        using var factory = new MediaManagerWebFactory();
        using var client = factory.CreateClient(MediaManagerWebFactory.NoRedirect());
        var admin = await factory.CreateUserAsync("yonetici", AppRoles.Admin);
        client.DefaultRequestHeaders.Add(MediaManagerWebFactory.UserHeader, admin.ToString());

        using (var invalid = await SubmitAsync(client, completed: "3"))
        {
            Assert.Contains("izlendi eşiğinden küçük olmalı", WebUtility.HtmlDecode(await invalid.Content.ReadAsStringAsync(Ct)), StringComparison.Ordinal);
        }

        Assert.Equal(90, factory.Services.GetRequiredService<IOptionsMonitor<PlaybackOptions>>().CurrentValue.CompletedPercent);

        using (var saved = await SubmitAsync(client, completed: "80"))
        {
            Assert.Equal(HttpStatusCode.OK, saved.StatusCode);
            Assert.Contains("Ayarlar kaydedildi.", await saved.Content.ReadAsStringAsync(Ct), StringComparison.Ordinal);
        }

        Assert.Equal(80, factory.Services.GetRequiredService<IOptionsMonitor<PlaybackOptions>>().CurrentValue.CompletedPercent);
        Assert.Equal("libx264", factory.Services.GetRequiredService<IOptionsMonitor<StreamingOptions>>().CurrentValue.Encoder);
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<MediaDbContext>();
        Assert.True(await db.AuditLog.AnyAsync(entry => entry.Action == AuditActions.ServerSettingsChanged && entry.UserId == admin, Ct));
    }

    private static Task<HttpResponseMessage> SubmitAsync(HttpClient client, string completed) =>
        HtmlForms.SubmitAsync(client, "/admin/settings", "server-settings", new Dictionary<string, string>
        {
            ["Form.ResumeMinimumPercent"] = "5",
            ["Form.CompletedPercent"] = completed,
            ["Form.MaxTranscodes"] = "2",
            ["Form.MaxSessions"] = "6",
            ["Form.MaxSessionsPerUser"] = "2",
            ["Form.Encoder"] = "Software",
            ["Form.MinimumFreeDiskGigabytes"] = "5",
            ["Form.ArtworkFrameSeconds"] = "60",
            ["Form.MissingRetentionDays"] = "30",
            ["Form.BackgroundScanEnabled"] = "true",
        }, Ct);
}
