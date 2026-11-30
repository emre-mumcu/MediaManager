using MediaManager.Application.Playback;
using MediaManager.Domain.Artworks;
using MediaManager.Domain.Libraries;
using MediaManager.Domain.Media;
using MediaManager.Domain.Playback;
using MediaManager.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace MediaManager.Application.Tests.Playback;

public sealed class PlaybackProgressServiceTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 29, 20, 0, 0, TimeSpan.Zero);
    private static readonly Guid Alice = Guid.CreateVersion7();
    private static readonly Guid Bob = Guid.CreateVersion7();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Progress_uses_the_analyzed_duration_and_is_per_user()
    {
        using var database = await TestDatabase.CreateAsync();
        var (itemId, fileId) = await SeedAsync(database, "Film", TimeSpan.FromMinutes(100));

        var outcome = await ReportAsync(database, Alice, fileId, TimeSpan.FromMinutes(30));

        Assert.Equal(ProgressOutcome.InProgress, outcome);
        Assert.Equal(TimeSpan.FromMinutes(30), (await StateAsync(database, Alice, itemId)).ResumePosition);
        Assert.Equal(TimeSpan.Zero, (await StateAsync(database, Bob, itemId)).ResumePosition);
    }

    [Fact]
    public async Task Unknown_file_is_null_and_unprobed_file_is_ignored()
    {
        using var database = await TestDatabase.CreateAsync();
        var (_, unprobedFile) = await SeedAsync(database, "Analiz bekliyor", duration: null);

        Assert.Null(await ReportAsync(database, Alice, Guid.CreateVersion7(), TimeSpan.FromMinutes(1)));
        Assert.Equal(ProgressOutcome.Ignored, await ReportAsync(database, Alice, unprobedFile, TimeSpan.FromMinutes(1)));

        await using var context = database.CreateContext();
        Assert.Equal(0, await context.UserItemData.CountAsync(Ct));
    }

    [Fact]
    public async Task Configured_thresholds_are_used()
    {
        using var database = await TestDatabase.CreateAsync();
        var (_, fileId) = await SeedAsync(database, "Film", TimeSpan.FromMinutes(100));
        var options = new PlaybackOptions { ResumeMinimumPercent = 20, CompletedPercent = 70 };

        Assert.Equal(ProgressOutcome.BelowResumeThreshold, await ReportAsync(database, Alice, fileId, TimeSpan.FromMinutes(15), options));
        Assert.Equal(ProgressOutcome.Completed, await ReportAsync(database, Alice, fileId, TimeSpan.FromMinutes(70), options));
    }

    [Fact]
    public async Task Continue_watching_lists_only_resumable_items_newest_first()
    {
        using var database = await TestDatabase.CreateAsync();
        var (older, olderFile) = await SeedAsync(database, "Eski", TimeSpan.FromMinutes(100), withThumb: true);
        var (newer, newerFile) = await SeedAsync(database, "Yeni", TimeSpan.FromMinutes(100));
        var (_, tooShortFile) = await SeedAsync(database, "Az izlenen", TimeSpan.FromMinutes(100));
        var (_, finishedFile) = await SeedAsync(database, "Biten", TimeSpan.FromMinutes(100));

        await ReportAsync(database, Alice, olderFile, TimeSpan.FromMinutes(25), at: Now);
        await ReportAsync(database, Alice, newerFile, TimeSpan.FromMinutes(60), at: Now.AddMinutes(5));
        await ReportAsync(database, Alice, tooShortFile, TimeSpan.FromMinutes(2), at: Now.AddMinutes(6));
        await ReportAsync(database, Alice, finishedFile, TimeSpan.FromMinutes(95), at: Now.AddMinutes(7));
        await ReportAsync(database, Bob, finishedFile, TimeSpan.FromMinutes(50), at: Now.AddMinutes(8));

        var list = await ContinueAsync(database, Alice);

        Assert.Equal([newer, older], list.Select(i => i.ItemId));
        Assert.Equal((60, (int?)null), (list[0].ProgressPercent, list[0].ThumbVersion));
        Assert.Equal((25, (int?)1, TimeSpan.FromMinutes(25)), (list[1].ProgressPercent, list[1].ThumbVersion, list[1].Position));
    }

    private static async Task<ProgressOutcome?> ReportAsync(
        TestDatabase database, Guid user, Guid fileId, TimeSpan position, PlaybackOptions? options = null, DateTimeOffset? at = null)
    {
        await using var context = database.CreateContext();
        var service = new PlaybackProgressService(context, new FixedCurrentUser(user), Options.Create(options ?? new PlaybackOptions()), new FixedTimeProvider(at ?? Now), TestAccess.Administrator(context, user));
        return await service.ReportAsync(fileId, position, Ct);
    }

    private static async Task<PlaybackState> StateAsync(TestDatabase database, Guid user, Guid itemId)
    {
        await using var context = database.CreateContext();
        return await new PlaybackProgressService(context, new FixedCurrentUser(user), Options.Create(new PlaybackOptions()), new FixedTimeProvider(Now), TestAccess.Administrator(context, user))
            .GetStateAsync(itemId, Ct);
    }

    private static async Task<IReadOnlyList<ContinueWatchingItem>> ContinueAsync(TestDatabase database, Guid user)
    {
        await using var context = database.CreateContext();
        return await new PlaybackProgressService(context, new FixedCurrentUser(user), Options.Create(new PlaybackOptions()), new FixedTimeProvider(Now), TestAccess.Administrator(context, user))
            .GetContinueWatchingAsync(Ct);
    }

    private static async Task<(Guid ItemId, Guid FileId)> SeedAsync(TestDatabase database, string title, TimeSpan? duration, bool withThumb = false)
    {
        var now = Now.UtcDateTime;
        await using var context = database.CreateContext();
        foreach (var user in new[] { Alice, Bob }.Where(id => !context.Users.Any(u => u.Id == id)))
        {
            await database.CreateUserAsync(user);
        }

        var library = await context.MediaLibraries.Include(l => l.Folders).FirstOrDefaultAsync(Ct);
        if (library is null)
        {
            library = MediaLibrary.Create("Filmler", LibraryKind.Movies, now);
            library.AddFolder(@"D:\Filmler", now);
            context.MediaLibraries.Add(library);
        }

        var movie = new Movie(library.Id, title, 2020, now);
        var file = movie.AddFile(library.Folders.Single().Id, $"{title}.mkv", 1, now);
        if (duration is { } value)
        {
            file.RecordProbe("matroska,webm", value, null, [], now);
        }

        context.MediaItems.Add(movie);
        if (withThumb)
        {
            context.Artworks.Add(Artwork.Create(movie.Id, ArtworkType.Thumb, ArtworkSource.VideoFrame, "t.webp", 400, 225, now, TimeSpan.FromSeconds(60)));
        }

        await context.SaveChangesAsync(Ct);
        return (movie.Id, file.Id);
    }
}
