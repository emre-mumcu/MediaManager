using MediaManager.Application.Playback;
using MediaManager.Application.Security;
using MediaManager.Application.Users;
using MediaManager.Domain.Accounts;
using MediaManager.Domain.Common;
using MediaManager.Domain.Libraries;
using MediaManager.Domain.Media;
using MediaManager.Testing;
using Microsoft.EntityFrameworkCore;

namespace MediaManager.Application.Tests.Playback;

/// <summary>Intro/outro elle işaretleme (İB 7.7): kayıt, sezona uygulama, silme, doğrulama ve yetki.</summary>
public sealed class MediaSegmentServiceTests
{
    private static readonly DateTime Now = new(2026, 12, 2, 12, 0, 0, DateTimeKind.Utc);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Intro_is_saved_updated_and_applied_to_unmarked_long_enough_episodes_of_the_season()
    {
        using var database = await TestDatabase.CreateAsync();
        var seed = await SeedAsync(database);
        await using var context = database.CreateContext();
        var service = new MediaSegmentService(context, TestAccess.Administrator(context));
        context.MediaSegments.Add(new MediaSegment(seed.Files[2], MediaSegmentType.Intro, TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(50)));
        await context.SaveChangesAsync(Ct);

        var result = await service.SaveAsync(seed.Files[0], MediaSegmentType.Intro, TimeSpan.FromSeconds(30), TimeSpan.FromSeconds(90), applyToSeason: true, Ct);

        // E1 kendisi, E2 işaretsiz → eklenir; E3'ün kendi işareti korunur; E4 kısa (60 sn) → eklenmez; başka sezon dokunulmaz.
        Assert.Equal(2, result.Affected);
        var intros = await context.MediaSegments.AsNoTracking().Where(s => s.Type == MediaSegmentType.Intro).ToDictionaryAsync(s => s.MediaFileId, s => (s.Start, s.End), Ct);
        Assert.Equal(3, intros.Count);
        Assert.Equal((TimeSpan.FromSeconds(30), TimeSpan.FromSeconds(90)), intros[seed.Files[1]]);
        Assert.Equal((TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(50)), intros[seed.Files[2]]);

        Assert.True((await service.SaveAsync(seed.Files[0], MediaSegmentType.Intro, TimeSpan.FromSeconds(31), TimeSpan.FromSeconds(91), false, Ct)).Succeeded);
        Assert.Equal(TimeSpan.FromSeconds(31), (await context.MediaSegments.AsNoTracking().SingleAsync(s => s.MediaFileId == seed.Files[0], Ct)).Start);
        Assert.Equal(1, (await service.ClearAsync(seed.Files[0], MediaSegmentType.Intro, Ct)).Affected);
        Assert.False(await context.MediaSegments.AnyAsync(s => s.MediaFileId == seed.Files[0], Ct));
    }

    [Fact]
    public async Task Invalid_times_users_without_edit_rights_and_hidden_files_are_refused()
    {
        using var database = await TestDatabase.CreateAsync();
        var seed = await SeedAsync(database);
        var outsider = await database.CreateUserAsync();
        await using var context = database.CreateContext();
        var admin = new MediaSegmentService(context, TestAccess.Administrator(context));

        Assert.Equal(SegmentEditError.Invalid, (await admin.SaveAsync(seed.Files[0], MediaSegmentType.Outro, TimeSpan.FromSeconds(90), TimeSpan.FromSeconds(30), false, Ct)).Error);
        Assert.Equal(SegmentEditError.Invalid, (await admin.SaveAsync(seed.Files[0], MediaSegmentType.Outro, TimeSpan.FromMinutes(39), TimeSpan.FromMinutes(41), false, Ct)).Error);

        var user = new MediaSegmentService(context, TestAccess.For(context, outsider, new AccessProfile([AppRoles.User], null, false)));
        Assert.Equal(SegmentEditError.NotFound, (await user.SaveAsync(seed.Files[0], MediaSegmentType.Intro, TimeSpan.Zero, TimeSpan.FromSeconds(10), false, Ct)).Error);
        context.UserLibraryAccess.Add(new UserLibraryAccess(outsider, seed.LibraryId, Now));
        await context.SaveChangesAsync(Ct);
        var viewer = new MediaSegmentService(context, TestAccess.For(context, outsider, new AccessProfile([AppRoles.User], null, false)));
        Assert.Equal(SegmentEditError.Forbidden, (await viewer.SaveAsync(seed.Files[0], MediaSegmentType.Intro, TimeSpan.Zero, TimeSpan.FromSeconds(10), false, Ct)).Error);
        Assert.Equal(SegmentEditError.Forbidden, (await viewer.ClearAsync(seed.Files[0], MediaSegmentType.Intro, Ct)).Error);
    }

    [Fact]
    public void Segment_end_must_be_after_start() =>
        Assert.Throws<DomainException>(() => new MediaSegment(Guid.CreateVersion7(), MediaSegmentType.Intro, TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(10)));

    private static async Task<Seed> SeedAsync(TestDatabase database)
    {
        var library = MediaLibrary.Create("Diziler", LibraryKind.TvShows, Now);
        var folder = library.AddFolder(@"D:\Diziler", Now);
        folder.UpdateStatus(SourceStatus.Online, Now);
        var series = new Series(library.Id, "Dizi", 2020, Now);
        var one = new Season(library.Id, series.Id, 1, Now);
        var two = new Season(library.Id, series.Id, 2, Now);
        var items = new List<MediaItem> { series, one, two };
        var files = new List<Guid>();
        foreach (var (season, number, length) in new[] { (one, 1, 40), (one, 2, 40), (one, 3, 40), (one, 4, 1), (two, 1, 40) })
        {
            var episode = new Episode(library.Id, series.Id, season.Id, number, null, null, null, Now);
            var file = episode.AddFile(folder.Id, $"S{season.IndexNumber:00}E{number:00}.mkv", 1, Now);
            file.RecordProbe("matroska,webm", TimeSpan.FromMinutes(length), null, [], Now);
            items.Add(episode);
            files.Add(file.Id);
        }

        await using var context = database.CreateContext();
        context.MediaLibraries.Add(library);
        context.MediaItems.AddRange(items);
        await context.SaveChangesAsync(Ct);
        return new Seed(library.Id, files);
    }

    private sealed record Seed(Guid LibraryId, IReadOnlyList<Guid> Files);
}
