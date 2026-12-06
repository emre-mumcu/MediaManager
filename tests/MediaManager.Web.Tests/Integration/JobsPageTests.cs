using System.Net;
using MediaManager.Application.Users;
using MediaManager.Domain.Operations;
using MediaManager.Infrastructure.Persistence;
using MediaManager.Web.Tests.Infrastructure;
using Microsoft.Extensions.DependencyInjection;

namespace MediaManager.Web.Tests.Integration;

/// <summary>Arka plan işleri ekranı (İB 9.5): yalnızca yöneticiler; hata ayrıntısı ve yeniden deneme düğmesi ön çizimde görünür.</summary>
public sealed class JobsPageTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Administrators_see_failed_jobs_with_details_and_others_are_refused()
    {
        using var factory = new MediaManagerWebFactory();
        using var client = factory.CreateClient(MediaManagerWebFactory.NoRedirect());
        var admin = await factory.CreateUserAsync("yonetici", AppRoles.Admin);
        var user = await factory.CreateUserAsync("ayse", AppRoles.User);
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MediaDbContext>();
            var job = BackgroundJob.Create(JobKind.ArtworkBatch, JobPriority.Normal, DateTime.UtcNow, maxAttempts: 1);
            job.Start(DateTime.UtcNow);
            job.Fail("ffmpeg çıkış kodu 1", DateTime.UtcNow);
            db.BackgroundJobs.Add(job);
            await db.SaveChangesAsync(Ct);
        }

        using (var request = new HttpRequestMessage(HttpMethod.Get, "/admin/jobs"))
        {
            request.Headers.Add(MediaManagerWebFactory.UserHeader, admin.ToString());
            using var response = await client.SendAsync(request, Ct);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            var html = await response.Content.ReadAsStringAsync(Ct);
            Assert.Contains("ffmpeg çıkış kodu 1", html, StringComparison.Ordinal);
            Assert.Contains("Yeniden dene", html, StringComparison.Ordinal);
        }

        using (var request = new HttpRequestMessage(HttpMethod.Get, "/admin/jobs"))
        {
            request.Headers.Add(MediaManagerWebFactory.UserHeader, user.ToString());
            using var response = await client.SendAsync(request, Ct);
            Assert.NotEqual(HttpStatusCode.OK, response.StatusCode);
        }
    }
}
