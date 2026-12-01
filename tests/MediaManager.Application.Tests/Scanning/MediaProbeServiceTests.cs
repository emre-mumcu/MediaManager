using MediaManager.Application.Abstractions;
using MediaManager.Application.Scanning;
using MediaManager.Domain.Libraries;
using MediaManager.Domain.Media;
using MediaManager.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace MediaManager.Application.Tests.Scanning;

public sealed class MediaProbeServiceTests
{
    private static readonly DateTime Now = new(2026, 11, 29, 12, 0, 0, DateTimeKind.Utc);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Pending_files_in_online_folders_are_probed_and_results_saved()
    {
        using var database = await TestDatabase.CreateAsync();
        var (libraryId, _) = await SeedAsync(database, (@"D:\Filmler", SourceStatus.Online, ["A (2001).mkv", "bozuk.mp4"]));
        var probe = new FakeMediaProbe()
            .Returns(@"D:\Filmler\A (2001).mkv", new ProbeResult(null, "matroska,webm", TimeSpan.FromMinutes(90), 8_000_000,
                [new MediaStream(0, MediaStreamType.Video, "hevc") { Width = 3840 }, new MediaStream(1, MediaStreamType.Audio, "eac3") { Language = "tur" }]))
            .Returns(@"D:\Filmler\bozuk.mp4", ProbeResult.Failure("moov atom not found"));

        var processed = await ProbeAsync(database, probe, libraryId);

        Assert.Equal(2, processed);
        await using var context = database.CreateContext();
        var files = await context.MediaFiles.Include(f => f.Streams).ToListAsync(Ct);
        var good = files.Single(f => f.RelativePath == "A (2001).mkv");
        Assert.Equal(TimeSpan.FromMinutes(90).Ticks, good.DurationTicks);
        Assert.Equal(2, good.Streams.Count);
        var broken = files.Single(f => f.RelativePath == "bozuk.mp4");
        Assert.Equal("moov atom not found", broken.ProbeError);
        Assert.All(files, f => Assert.Equal(Now, f.ProbedAt));
    }

    [Fact]
    public async Task Offline_folders_and_already_probed_files_are_skipped()
    {
        using var database = await TestDatabase.CreateAsync();
        var (libraryId, _) = await SeedAsync(database,
            (@"D:\Filmler", SourceStatus.Online, ["A (2001).mkv"]),
            (@"F:\USB", SourceStatus.Offline, ["B (2002).mkv"]));
        var probe = new FakeMediaProbe();

        await ProbeAsync(database, probe, libraryId);
        await ProbeAsync(database, probe, libraryId);

        Assert.Equal([@"D:\Filmler\A (2001).mkv"], probe.ProbedPaths);
    }

    [Fact]
    public async Task Missing_files_are_not_probed()
    {
        using var database = await TestDatabase.CreateAsync();
        var (libraryId, _) = await SeedAsync(database, (@"D:\Filmler", SourceStatus.Online, ["A (2001).mkv", "Kayıp (2002).mkv"]));
        await using (var context = database.CreateContext())
        {
            (await context.MediaFiles.SingleAsync(f => f.RelativePath == "Kayıp (2002).mkv", Ct)).MarkMissing(Now);
            await context.SaveChangesAsync(Ct);
        }

        var probe = new FakeMediaProbe();
        await ProbeAsync(database, probe, libraryId);

        Assert.Equal([@"D:\Filmler\A (2001).mkv"], probe.ProbedPaths);
    }

    [Fact]
    public async Task Unavailable_probe_fails_the_job_and_leaves_files_pending()
    {
        using var database = await TestDatabase.CreateAsync();
        var (libraryId, _) = await SeedAsync(database, (@"D:\Filmler", SourceStatus.Online, ["A (2001).mkv"]));

        await Assert.ThrowsAsync<InvalidOperationException>(() => ProbeAsync(database, new FakeMediaProbe(available: false), libraryId));

        await using var context = database.CreateContext();
        Assert.Null((await context.MediaFiles.SingleAsync(Ct)).ProbedAt);
    }

    private static async Task<(Guid LibraryId, MediaLibrary Library)> SeedAsync(
        TestDatabase database,
        params (string Path, SourceStatus Status, string[] Files)[] folders)
    {
        var library = MediaLibrary.Create("Filmler", LibraryKind.Movies, Now);
        var items = new List<MediaItem>();
        foreach (var (path, status, files) in folders)
        {
            var folder = library.AddFolder(path, Now);
            folder.UpdateStatus(status, Now);
            foreach (var file in files)
            {
                var item = new Video(library.Id, file, Now);
                item.AddFile(folder.Id, file, 10, Now);
                items.Add(item);
            }
        }

        await using var context = database.CreateContext();
        context.MediaLibraries.Add(library);
        context.MediaItems.AddRange(items);
        await context.SaveChangesAsync(Ct);
        return (library.Id, library);
    }

    private static async Task<int> ProbeAsync(TestDatabase database, IMediaProbe probe, Guid libraryId)
    {
        await using var context = database.CreateContext();
        var service = new MediaProbeService(context, probe, new PassThroughWriteGate(), new FixedTimeProvider(Now), TestServices.Metadata(context, new FakeMediaFileSystem(), Now), NullLogger<MediaProbeService>.Instance);
        return await service.ProbePendingAsync(libraryId, new RecordingProgress(), Ct);
    }
}
