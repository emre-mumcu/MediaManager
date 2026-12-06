using MediaManager.Application.Administration;
using MediaManager.Application.Jobs;
using MediaManager.Domain.Libraries;
using MediaManager.Domain.Media;
using MediaManager.Domain.Operations;
using MediaManager.Testing;

namespace MediaManager.Application.Tests.Administration;

/// <summary>Yönetim paneli özeti (İB 10.1): içerik sayıları, erişilemeyen kaynaklar ve işler.</summary>
public sealed class DashboardServiceTests
{
    private static readonly DateTime Now = new(2026, 12, 6, 12, 0, 0, DateTimeKind.Utc);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Summary_counts_content_sources_and_failed_jobs()
    {
        using var database = await TestDatabase.CreateAsync();
        await using (var context = database.CreateContext())
        {
            var library = MediaLibrary.Create("Filmler", LibraryKind.Movies, Now);
            var online = library.AddFolder(@"D:\Filmler", Now);
            online.UpdateStatus(SourceStatus.Online, Now);
            var offline = library.AddFolder(@"\\nas\filmler", Now);
            offline.UpdateStatus(SourceStatus.Offline, Now);
            var movie = new Movie(library.Id, "Film", 2020, Now);
            movie.AddFile(online.Id, "Film.mkv", 1_000, Now);
            var other = new Movie(library.Id, "Başka", 2021, Now);
            other.AddFile(online.Id, "Baska.mkv", 500, Now);
            var series = new Series(library.Id, "Dizi", 2020, Now);
            var season = new Season(library.Id, series.Id, 1, Now);
            var episode = new Episode(library.Id, series.Id, season.Id, 1, null, null, null, Now);
            var failed = BackgroundJob.Create(JobKind.LibraryScan, JobPriority.Normal, Now, library.Id, maxAttempts: 1);
            failed.Start(Now);
            failed.Fail("hata", Now);
            context.MediaLibraries.Add(library);
            context.MediaItems.AddRange(movie, other, series, season, episode);
            context.BackgroundJobs.Add(failed);
            await context.SaveChangesAsync(Ct);
        }

        await using var check = database.CreateContext();
        var summary = await new DashboardService(check, new FixedUserAccounts(), new JobsService(check)).GetAsync(Ct);

        Assert.Equal((1, 2), (summary.Libraries, summary.Folders));
        Assert.Equal(new ContentCounts(2, 1, 1, 0, 0, 2, 1_500), summary.Content);
        Assert.Equal([@"\\nas\filmler"], summary.SourceProblems.Select(p => p.Path));
        Assert.Equal(1, summary.FailedJobs);
        Assert.Equal("Filmler", summary.RecentJobs.Single().TargetName);
    }
}
