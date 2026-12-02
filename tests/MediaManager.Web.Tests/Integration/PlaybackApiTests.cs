using System.Net;
using System.Text.Json;
using MediaManager.Application.Abstractions;
using MediaManager.Application.Users;
using MediaManager.Domain.Libraries;
using MediaManager.Domain.Media;
using MediaManager.Infrastructure.Identity;
using MediaManager.Infrastructure.Persistence;
using MediaManager.Web.Tests.Infrastructure;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static MediaManager.Web.Tests.Integration.UserManagementTests;

namespace MediaManager.Web.Tests.Integration;

/// <summary><c>POST /api/playback/{itemId}/start</c>: karar, gerekçe metinleri, erişim ve kullanıcı izni (İB 7.2).</summary>
public sealed class PlaybackApiTests
{
    private static readonly object Chrome = new
    {
        containers = new[] { "mp4", "webm" },
        video = new[] { "h264", "vp9", "av1" },
        audio = new[] { "aac", "opus", "mp3" },
        adaptiveStreaming = true,
    };

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Decision_is_returned_with_localized_reasons()
    {
        using var factory = Factory();
        var seed = await SeedAsync(factory);
        using var admin = ClientFor(factory, null);

        var direct = await StartAsync(admin, seed.Mp4Item);
        Assert.Equal(("DirectPlay", $"api/stream/{seed.Mp4File}"), (direct.GetProperty("method").GetString(), direct.GetProperty("streamUrl").GetString()));

        var remux = await StartAsync(admin, seed.MkvItem);
        Assert.Equal("DirectStream", remux.GetProperty("method").GetString());
        Assert.Equal($"api/hls/{RecordingSessions.SessionId}/index.m3u8", remux.GetProperty("streamUrl").GetString());
        Assert.Equal(RecordingSessions.SessionId, remux.GetProperty("sessionId").GetGuid());
        var request = Assert.Single(factory.Services.GetRequiredService<RecordingSessions>().Requests);
        Assert.Equal((@"D:\Filmler\Mkv (2020).mkv", 0, (int?)1, true), (request.SourcePath, request.VideoStreamIndex, request.AudioStreamIndex, request.TranscodeAudio));
        var reasons = remux.GetProperty("reasons").EnumerateArray().Select(r => (r.GetProperty("code").GetString(), r.GetProperty("text").GetString())).ToList();
        Assert.Equal([("ContainerNotSupported", "Tarayıcı bu dosya biçimini (kapsayıcı) oynatamıyor."), ("AudioCodecNotSupported", "Tarayıcı bu ses biçimini oynatamıyor.")], reasons);
    }

    [Fact]
    public async Task Users_without_transcoding_permission_get_unavailable_and_outsiders_404()
    {
        using var factory = Factory();
        var seed = await SeedAsync(factory);
        var user = await factory.CreateUserAsync("ayse", AppRoles.User, libraryIds: seed.LibraryId);
        var outsider = await factory.CreateUserAsync("mehmet", AppRoles.User);
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var account = (await users.FindByIdAsync(user.ToString()))!;
            account.CanTranscode = false;
            await users.UpdateAsync(account);
        }

        using var client = ClientFor(factory, user);
        var hevc = await StartAsync(client, seed.HevcItem);
        Assert.Equal("Unavailable", hevc.GetProperty("method").GetString());
        Assert.Contains(hevc.GetProperty("reasons").EnumerateArray(), r => r.GetProperty("code").GetString() == "TranscodingNotAllowed");
        Assert.Equal("DirectPlay", (await StartAsync(client, seed.Mp4Item)).GetProperty("method").GetString());

        using var stranger = ClientFor(factory, outsider);
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(stranger, seed.Mp4Item, withHeader: true)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await SendAsync(client, seed.Mp4Item, withHeader: false)).StatusCode);
    }

    [Fact]
    public async Task Player_lists_subtitles_and_subtitle_endpoints_check_access()
    {
        using var factory = Factory();
        var seed = await SeedAsync(factory);
        var outsider = await factory.CreateUserAsync("mehmet", AppRoles.User);
        Guid externalId;
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MediaDbContext>();
            var file = await db.MediaFiles.Include(f => f.Streams).SingleAsync(f => f.Id == seed.Mp4File, Ct);
            file.RecordProbe("mov,mp4", TimeSpan.FromMinutes(90), 4_000_000,
            [
                new MediaStream(0, MediaStreamType.Video, "h264"),
                new MediaStream(2, MediaStreamType.Subtitle, "mov_text") { Language = "tur", IsForced = true },
                new MediaStream(3, MediaStreamType.Subtitle, "hdmv_pgs_subtitle") { Language = "eng", IsImageSubtitle = true },
            ], DateTime.UtcNow);
            var external = new ExternalSubtitle(seed.Mp4File, "Mp4 (2020).en.sdh.srt", "srt", "eng", false, false, true, 10, DateTime.UtcNow);
            db.ExternalSubtitles.Add(external);
            await db.SaveChangesAsync(Ct);
            externalId = external.Id;
        }

        using var admin = ClientFor(factory, null);
        var page = await admin.GetStringAsync($"/play/{seed.Mp4Item}", Ct);
        Assert.Contains($"data-mm-subtitle=\"api/subs/{seed.Mp4File}/embedded/2\" data-mm-subtitle-label=\"Türkçe · zorunlu\" data-mm-subtitle-preferred=\"true\"", page, StringComparison.Ordinal);
        Assert.Contains($"data-mm-subtitle=\"api/subs/{seed.Mp4File}/external/{externalId}\" data-mm-subtitle-label=\"İngilizce · işitme engelliler için\"", page, StringComparison.Ordinal);
        Assert.Contains("görüntü · videoya gömülür", page, StringComparison.Ordinal);
        Assert.Contains("data-mm-subtitle-burn=\"3\"", page, StringComparison.Ordinal);
        Assert.Contains("data-mm-quality=\"4000\"", page, StringComparison.Ordinal);
        Assert.Contains("data-mm-action=\"subtitles\"", page, StringComparison.Ordinal);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await admin.GetAsync($"/api/subs/{seed.Mp4File}/embedded/3", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync($"/api/subs/{seed.Mp4File}/embedded/9", Ct)).StatusCode);
        using var stranger = ClientFor(factory, outsider);
        Assert.Equal(HttpStatusCode.NotFound, (await stranger.GetAsync($"/api/subs/{seed.Mp4File}/embedded/2", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await stranger.GetAsync($"/api/subs/{seed.Mp4File}/external/{externalId}", Ct)).StatusCode);
    }

    [Fact]
    public async Task Player_lists_audio_tracks_and_a_non_default_track_is_remuxed()
    {
        using var factory = Factory();
        var seed = await SeedAsync(factory);
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MediaDbContext>();
            var file = await db.MediaFiles.Include(f => f.Streams).SingleAsync(f => f.Id == seed.Mp4File, Ct);
            file.RecordProbe("mov,mp4", TimeSpan.FromMinutes(90), 4_000_000,
            [
                new MediaStream(0, MediaStreamType.Video, "h264"),
                new MediaStream(1, MediaStreamType.Audio, "aac") { Language = "tur", Channels = 2, IsDefault = true },
                new MediaStream(2, MediaStreamType.Audio, "eac3") { Language = "eng", Channels = 6, Title = "Yönetmen yorumu" },
            ], DateTime.UtcNow);
            await db.SaveChangesAsync(Ct);
        }

        using var admin = ClientFor(factory, null);
        var page = await admin.GetStringAsync($"/play/{seed.Mp4Item}", Ct);
        Assert.Contains("data-mm-audio=\"1\" data-mm-audio-lang=\"tur\" data-mm-audio-default=\"true\"", page, StringComparison.Ordinal);
        Assert.Contains("İngilizce · Yönetmen yorumu", page, StringComparison.Ordinal);
        Assert.Contains("E-AC-3 5.1", page, StringComparison.Ordinal);

        var request = new HttpRequestMessage(HttpMethod.Post, $"/api/playback/{seed.Mp4Item}/start")
        {
            Content = JsonContent.Create(new { containers = new[] { "mp4" }, video = new[] { "h264" }, audio = new[] { "aac" }, adaptiveStreaming = true, audioStreamIndex = 2 }),
        };
        request.Headers.Add("X-MM-Request", "1");
        using var response = await admin.SendAsync(request, Ct);
        var result = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Ct)).RootElement;
        Assert.Equal("DirectStream", result.GetProperty("method").GetString());
        var session = factory.Services.GetRequiredService<RecordingSessions>().Requests.Last();
        Assert.Equal((2, true), (session.AudioStreamIndex!.Value, session.TranscodeAudio));
    }

    [Fact]
    public async Task Editors_mark_intros_and_the_player_offers_to_skip_them()
    {
        using var factory = Factory();
        var seed = await SeedAsync(factory);
        var viewer = await factory.CreateUserAsync("ayse", AppRoles.User, libraryIds: seed.LibraryId);
        using var admin = ClientFor(factory, null);
        Assert.Contains("data-mm-mark-type=\"intro\"", await admin.GetStringAsync($"/play/{seed.Mp4Item}", Ct), StringComparison.Ordinal);

        using (var saved = await PostAsync(admin, $"/api/segments/{seed.Mp4File}/Intro", new { startSeconds = 5, endSeconds = 65.5 }))
        {
            Assert.Equal(HttpStatusCode.OK, saved.StatusCode);
        }

        using var client = ClientFor(factory, viewer);
        var page = await client.GetStringAsync($"/play/{seed.Mp4Item}", Ct);
        Assert.Contains("data-mm-segment=\"intro\" data-mm-start=\"5\" data-mm-end=\"65.5\"", page, StringComparison.Ordinal);
        Assert.Contains("data-mm-label-intro=\"İntro&#x27;yu atla\"", page, StringComparison.Ordinal);
        Assert.DoesNotContain("data-mm-mark-type", page, StringComparison.Ordinal);
        using (var forbidden = await PostAsync(client, $"/api/segments/{seed.Mp4File}/intro/clear", new { }))
        {
            Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
        }

        using var unknownType = await PostAsync(admin, $"/api/segments/{seed.Mp4File}/opening", new { startSeconds = 0, endSeconds = 1 });
        Assert.Equal(HttpStatusCode.BadRequest, unknownType.StatusCode);
    }

    [Fact]
    public async Task Active_streams_page_shows_started_playback_to_administrators_only()
    {
        using var factory = Factory();
        var seed = await SeedAsync(factory);
        var viewer = await factory.CreateUserAsync("ayse", AppRoles.User, libraryIds: seed.LibraryId);
        using var admin = ClientFor(factory, null);
        Assert.Contains("Şu anda izlenen içerik yok", await admin.GetStringAsync("/admin/streams", Ct), StringComparison.Ordinal);

        using var client = ClientFor(factory, viewer);
        (await SendAsync(client, seed.MkvItem, withHeader: true)).Dispose();

        var page = await admin.GetStringAsync("/admin/streams", Ct);
        Assert.Contains(">ayse</td>", page, StringComparison.Ordinal);
        Assert.Contains($"href=\"items/{seed.MkvItem}\">Mkv</a>", page, StringComparison.Ordinal);
        Assert.Contains("Doğrudan akış", page, StringComparison.Ordinal);
        Assert.Contains("Tarayıcı bu ses biçimini oynatamıyor.", page, StringComparison.Ordinal);
        Assert.Contains("Kopyalanıyor (yeniden paketleme)", page, StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/admin/streams", Ct)).StatusCode);
    }

    private static Task<HttpResponseMessage> PostAsync(HttpClient client, string url, object body)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, url) { Content = JsonContent.Create(body) };
        request.Headers.Add("X-MM-Request", "1");
        return client.SendAsync(request, Ct);
    }

    private static MediaManagerWebFactory Factory() =>
        new MediaManagerWebFactory().WithServices(services =>
        {
            services.AddScoped<IFfmpegConfiguration, AvailableFfmpeg>();
            services.AddSingleton<RecordingSessions>();
            services.AddSingleton<IStreamingSessions>(provider => provider.GetRequiredService<RecordingSessions>());
        });

    private static async Task<JsonElement> StartAsync(HttpClient client, Guid itemId)
    {
        using var response = await SendAsync(client, itemId, withHeader: true);
        response.EnsureSuccessStatusCode();
        return JsonDocument.Parse(await response.Content.ReadAsStringAsync(Ct)).RootElement.Clone();
    }

    private static Task<HttpResponseMessage> SendAsync(HttpClient client, Guid itemId, bool withHeader)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, $"/api/playback/{itemId}/start") { Content = JsonContent.Create(Chrome) };
        if (withHeader)
        {
            request.Headers.Add("X-MM-Request", "1");
        }

        return client.SendAsync(request, Ct);
    }

    private static async Task<Seed> SeedAsync(MediaManagerWebFactory factory)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<MediaDbContext>();
        var now = DateTime.UtcNow;
        var library = MediaLibrary.Create("Filmler", LibraryKind.Movies, now);
        var folder = library.AddFolder(@"D:\Filmler", now);
        folder.UpdateStatus(SourceStatus.Online, now);
        (Movie Movie, MediaFile File) Add(string title, string fileName, string container, string video, string audio, int bitDepth = 8)
        {
            var movie = new Movie(library.Id, title, 2020, now);
            var file = movie.AddFile(folder.Id, fileName, 1, now);
            file.RecordProbe(container, TimeSpan.FromMinutes(90), 4_000_000,
                [new MediaStream(0, MediaStreamType.Video, video) { BitDepth = bitDepth }, new MediaStream(1, MediaStreamType.Audio, audio)], now);
            db.MediaItems.Add(movie);
            return (movie, file);
        }

        var mp4 = Add("Mp4", "Mp4 (2020).mp4", "mov,mp4,m4a,3gp,3g2,mj2", "h264", "aac");
        var mkv = Add("Mkv", "Mkv (2020).mkv", "matroska,webm", "h264", "ac3");
        var hevc = Add("Hevc", "Hevc (2020).mkv", "matroska,webm", "hevc", "aac", bitDepth: 10);
        db.MediaLibraries.Add(library);
        await db.SaveChangesAsync(Ct);
        return new Seed(library.Id, mp4.Movie.Id, mp4.File.Id, mkv.Movie.Id, hevc.Movie.Id);
    }

    private sealed record Seed(Guid LibraryId, Guid Mp4Item, Guid Mp4File, Guid MkvItem, Guid HevcItem);

    /// <summary>Oturum açmadan istekleri kaydeder (FFmpeg süreci başlatılmaz; oturum yönetimi Infrastructure testlerinde).</summary>
    private sealed class RecordingSessions : IStreamingSessions
    {
        public static readonly Guid SessionId = new("019a0000-0000-7000-8000-0000000000ff");

        public System.Collections.Concurrent.ConcurrentQueue<StreamRequest> Requests { get; } = new();

        public Task<StreamStartResult> StartAsync(StreamRequest request, CancellationToken cancellationToken)
        {
            Requests.Enqueue(request);
            return Task.FromResult(StreamStartResult.Started(SessionId, request.Video is null ? "copy" : "Nvenc"));
        }

        public Task<string?> GetFileAsync(Guid sessionId, Guid userId, string fileName, CancellationToken cancellationToken) => Task.FromResult<string?>(null);

        public bool Touch(Guid sessionId, Guid userId) => false;

        public void Stop(Guid sessionId, Guid userId)
        {
        }
    }

    /// <summary>Testte FFmpeg kurulu sayılır; karar sunucu durumundan bağımsız sınanır.</summary>
    private sealed class AvailableFfmpeg : IFfmpegConfiguration
    {
        private static readonly FfmpegCheck Available = new(true, @"C:\FFmpeg\bin", "test");

        public Task<FfmpegCheck> GetCurrentAsync(CancellationToken cancellationToken) => Task.FromResult(Available);

        public Task<FfmpegCheck> CheckAsync(string? directory, CancellationToken cancellationToken) => Task.FromResult(Available);

        public Task<FfmpegCheck> SaveAsync(string? directory, CancellationToken cancellationToken) => Task.FromResult(Available);
    }
}
