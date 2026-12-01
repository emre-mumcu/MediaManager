using System.Collections.Concurrent;
using MediaManager.Application.Abstractions;
using MediaManager.Application.Playback;
using MediaManager.Application.Security;
using MediaManager.Application.Users;
using MediaManager.Domain.Libraries;
using MediaManager.Domain.Media;
using MediaManager.Testing;
using Microsoft.EntityFrameworkCore;

namespace MediaManager.Application.Tests.Playback;

/// <summary>Altyazı sunumu (İB 7.3): önbellek, kaynak değişince yeniden çeviri, erişim, görüntü tabanlı altyazı, boyut sınırı.</summary>
public sealed class SubtitleServiceTests : IDisposable
{
    private static readonly DateTime Now = new(2026, 12, 1, 12, 0, 0, DateTimeKind.Utc);
    private readonly TemporaryDirectory _cache = new("mm-subs-cache-");
    private readonly RecordingConverter _converter = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Embedded_subtitle_is_converted_once_and_again_when_the_video_changes()
    {
        using var database = await TestDatabase.CreateAsync();
        var seed = await SeedAsync(database);
        var conversions = new SubtitleConversions(_converter, Paths());

        await using (var context = database.CreateContext())
        {
            var service = new SubtitleService(context, TestAccess.Administrator(context), conversions);
            var (status, file) = await service.GetEmbeddedAsync(seed.FileId, 2, Ct);
            Assert.Equal(SubtitleStatus.Found, status);
            Assert.StartsWith(Path.Combine(_cache.Path, "subtitles"), file!.Path, StringComparison.OrdinalIgnoreCase);
            Assert.Equal(SubtitleStatus.Found, (await service.GetEmbeddedAsync(seed.FileId, 2, Ct)).Status);
        }

        Assert.Equal([(@"D:\Filmler\Film (2010).mkv", (int?)2)], _converter.Calls);

        await using (var context = database.CreateContext())
        {
            var media = await context.MediaFiles.SingleAsync(f => f.Id == seed.FileId, Ct);
            media.UpdateFileInfo(2000, Now.AddDays(1));
            await context.SaveChangesAsync(Ct);
            var (_, file) = await new SubtitleService(context, TestAccess.Administrator(context), conversions).GetEmbeddedAsync(seed.FileId, 2, Ct);
            Assert.Single(Directory.GetFiles(Path.GetDirectoryName(file!.Path)!, "e2-*.vtt"));
        }

        Assert.Equal(2, _converter.Calls.Count);
    }

    [Fact]
    public async Task Image_subtitles_unknown_tracks_large_files_and_hidden_items_are_refused()
    {
        using var database = await TestDatabase.CreateAsync();
        var seed = await SeedAsync(database);
        var outsider = await database.CreateUserAsync();
        await using var context = database.CreateContext();
        var service = new SubtitleService(context, TestAccess.Administrator(context), new SubtitleConversions(_converter, Paths()));

        Assert.Equal(SubtitleStatus.ImageBased, (await service.GetEmbeddedAsync(seed.FileId, 3, Ct)).Status);
        Assert.Equal(SubtitleStatus.NotFound, (await service.GetEmbeddedAsync(seed.FileId, 0, Ct)).Status);
        Assert.Equal(SubtitleStatus.Found, (await service.GetExternalAsync(seed.FileId, seed.ExternalId, Ct)).Status);
        Assert.Equal((@"D:\Filmler\Film (2010).tr.srt", (int?)null), _converter.Calls.Single());
        Assert.Equal(SubtitleStatus.Failed, (await service.GetExternalAsync(seed.FileId, seed.LargeId, Ct)).Status);
        Assert.Equal(SubtitleStatus.NotFound, (await service.GetExternalAsync(seed.OtherFileId, seed.ExternalId, Ct)).Status);

        var hidden = new SubtitleService(context, TestAccess.For(context, outsider, new AccessProfile([AppRoles.User], null, false)),
            new SubtitleConversions(_converter, Paths()));
        Assert.Equal(SubtitleStatus.NotFound, (await hidden.GetEmbeddedAsync(seed.FileId, 2, Ct)).Status);
        Assert.Equal(SubtitleStatus.NotFound, (await hidden.GetExternalAsync(seed.FileId, seed.ExternalId, Ct)).Status);
    }

    [Fact]
    public async Task Failed_conversion_is_reported_and_retried_next_time()
    {
        using var database = await TestDatabase.CreateAsync();
        var seed = await SeedAsync(database);
        await using var context = database.CreateContext();
        var service = new SubtitleService(context, TestAccess.Administrator(context), new SubtitleConversions(_converter, Paths()));

        _converter.Fail = true;
        Assert.Equal(SubtitleStatus.Failed, (await service.GetEmbeddedAsync(seed.FileId, 2, Ct)).Status);
        _converter.Fail = false;
        Assert.Equal(SubtitleStatus.Found, (await service.GetEmbeddedAsync(seed.FileId, 2, Ct)).Status);
    }

    public void Dispose() => _cache.Dispose();

    private AppPaths Paths() => new(_cache.Path, _cache.Path, _cache.Path, _cache.Path, _cache.Path, _cache.Path, _cache.Path);

    private static async Task<Seed> SeedAsync(TestDatabase database)
    {
        var library = MediaLibrary.Create("Filmler", LibraryKind.Movies, Now);
        var folder = library.AddFolder(@"D:\Filmler", Now);
        folder.UpdateStatus(SourceStatus.Online, Now);
        var movie = new Movie(library.Id, "Film", 2010, Now);
        var file = movie.AddFile(folder.Id, "Film (2010).mkv", 1000, Now);
        file.RecordProbe("matroska,webm", TimeSpan.FromMinutes(90), null,
        [
            new MediaStream(0, MediaStreamType.Video, "h264"),
            new MediaStream(1, MediaStreamType.Audio, "aac"),
            new MediaStream(2, MediaStreamType.Subtitle, "subrip"),
            new MediaStream(3, MediaStreamType.Subtitle, "hdmv_pgs_subtitle") { IsImageSubtitle = true },
        ], Now);
        var other = new Movie(library.Id, "Diğer", 2011, Now);
        var otherFile = other.AddFile(folder.Id, "Diğer (2011).mkv", 1000, Now);
        var external = new ExternalSubtitle(file.Id, "Film (2010).tr.srt", "srt", "tur", false, false, false, 100, Now);
        var large = new ExternalSubtitle(file.Id, "Film (2010).en.srt", "srt", "eng", false, false, false, SubtitleService.MaxExternalBytes + 1, Now);
        await using var context = database.CreateContext();
        context.MediaLibraries.Add(library);
        context.MediaItems.AddRange(movie, other);
        context.ExternalSubtitles.AddRange(external, large);
        await context.SaveChangesAsync(Ct);
        return new Seed(file.Id, otherFile.Id, external.Id, large.Id);
    }

    private sealed record Seed(Guid FileId, Guid OtherFileId, Guid ExternalId, Guid LargeId);

    /// <summary>Çağrıları kaydeder ve basit bir WebVTT yazar.</summary>
    private sealed class RecordingConverter : ISubtitleConverter
    {
        private readonly ConcurrentQueue<(string Source, int? Stream)> _calls = new();

        public bool Fail { get; set; }

        public List<(string Source, int? Stream)> Calls => [.. _calls];

        public async Task<bool> ConvertAsync(string sourcePath, int? streamIndex, string outputPath, CancellationToken cancellationToken)
        {
            _calls.Enqueue((sourcePath, streamIndex));
            if (Fail)
            {
                return false;
            }

            await File.WriteAllTextAsync(outputPath, "WEBVTT\n", cancellationToken);
            return true;
        }
    }
}
