using MediaManager.Application.Abstractions;
using MediaManager.Application.Playback;
using MediaManager.Web.Localization;
using MediaManager.Web.Resources;
using MediaManager.Web.Security;
using Microsoft.Extensions.Localization;

namespace MediaManager.Web.Endpoints;

/// <summary>Oynatıcının başlangıç isteği: tarayıcı yetenekleri ve seçimler (Architecture §6.7).</summary>
/// <param name="FileId">Sürüm veya parça; yoksa ilk kullanılabilir dosya.</param>
/// <param name="Containers">Desteklenen kapsayıcılar.</param>
/// <param name="Video">Desteklenen video codec anahtarları.</param>
/// <param name="Audio">Desteklenen ses codec anahtarları.</param>
/// <param name="AdaptiveStreaming">HLS oynatılabilir mi.</param>
/// <param name="AudioStreamIndex">Seçilen ses akışı.</param>
/// <param name="SubtitleStreamIndex">Seçilen gömülü altyazı.</param>
/// <param name="StartSeconds">HLS oturumunun başlayacağı konum (kaldığı yer veya sarma).</param>
/// <param name="ReplacesSessionId">Aynı oynatıcının önceki oturumu; kapatılır.</param>
/// <param name="MaxBitrateKbps">Seçilen kalitenin bit hızı sınırı (kbps); yoksa otomatik.</param>
internal sealed record PlaybackStartRequest(
    Guid? FileId,
    IReadOnlyList<string>? Containers,
    IReadOnlyList<string>? Video,
    IReadOnlyList<string>? Audio,
    bool AdaptiveStreaming,
    int? AudioStreamIndex,
    int? SubtitleStreamIndex,
    double? StartSeconds = null,
    Guid? ReplacesSessionId = null,
    int? MaxBitrateKbps = null);

/// <summary>İşaret isteği: başlangıç ve bitiş (saniye); bölümde aynı zamanları sezonun işaretsiz bölümlerine de uygula.</summary>
internal sealed record SegmentRequest(double StartSeconds, double EndSeconds, bool ApplyToSeason = false);

/// <summary>Gerekçe: kod ve kullanıcının dilinde metin.</summary>
internal sealed record PlaybackReasonText(string Code, string Text);

/// <summary>
/// Karar. DirectPlay'de <c>StreamUrl</c> dosyanın kendisidir; DirectStream'de HLS listesidir ve <c>SessionId</c>, <c>StartSeconds</c>
/// doludur (Transcode da HLS oturumudur, İB 7.5). Oturum açılamadıysa <c>Error</c> kullanıcının dilinde nedendir.
/// </summary>
internal sealed record PlaybackStartResponse(
    Guid FileId, string Method, IReadOnlyList<PlaybackReasonText> Reasons, string? StreamUrl, Guid? SessionId = null, double StartSeconds = 0, string? Error = null);

/// <summary>
/// Oynatma API'si (İB 7.2, 7.4). <c>POST /api/playback/{itemId}/start</c> ve HLS oturum uçları. Durum değiştiren istekler
/// <c>X-MM-Request: 1</c> ister (Risks.md S10). Öğe kullanıcıya görünmüyorsa 404 (ADR-0015); HLS dosyaları yalnızca oturum sahibine
/// sunulur ve adları sabit kalıba uymalıdır (ADR-0019).
/// </summary>
internal static class PlaybackEndpoints
{
    /// <summary>Makul olmayan başlangıç konumları (7 günden uzun) yok sayılır.</summary>
    private const double MaximumStartSeconds = 7 * 24 * 3600;

    /// <summary>İstemcinin seçebileceği en yüksek kalite sınırı (kbps); daha büyüğü "otomatik" sayılır.</summary>
    private const int MaximumQualityKbps = 200_000;

    public static IEndpointRouteBuilder MapPlaybackEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapPost("/api/playback/{itemId:guid}/start", StartAsync).RequireClientHeader();
        endpoints.MapGet("/api/hls/{sessionId:guid}/{file}", HlsFileAsync);
        endpoints.MapPost("/api/hls/{sessionId:guid}/ping", Ping).RequireClientHeader();
        endpoints.MapPost("/api/hls/{sessionId:guid}/stop", Stop).RequireClientHeader();
        endpoints.MapPost("/api/segments/{fileId:guid}/{type}", SaveSegmentAsync).RequireClientHeader();
        endpoints.MapPost("/api/segments/{fileId:guid}/{type}/clear", ClearSegmentAsync).RequireClientHeader();
        return endpoints;
    }

    internal static async Task<IResult> StartAsync(
        Guid itemId, PlaybackStartRequest request, PlaybackStartService playback, IStringLocalizer<EnumText> text, CancellationToken cancellationToken)
    {
        var client = ClientProfile.From(request.Containers, request.Video, request.Audio, request.AdaptiveStreaming);
        var startSeconds = request.StartSeconds is { } seconds && double.IsFinite(seconds) ? Math.Clamp(seconds, 0, MaximumStartSeconds) : 0;
        var quality = request.MaxBitrateKbps is > 0 and <= MaximumQualityKbps ? request.MaxBitrateKbps : null;
        var options = new PlaybackStartOptions(request.AudioStreamIndex, request.SubtitleStreamIndex, TimeSpan.FromSeconds(startSeconds), request.ReplacesSessionId, quality);
        var start = await playback.StartAsync(itemId, request.FileId, client, options, cancellationToken);
        if (start is null)
        {
            return Results.NotFound();
        }

        var decision = start.Decision;
        var url = decision.Method == PlaybackMethod.DirectPlay ? $"api/stream/{start.FileId}"
            : start.SessionId is { } session ? $"api/hls/{session}/index.m3u8"
            : null;
        return Results.Ok(new PlaybackStartResponse(
            start.FileId,
            decision.Method.ToString(),
            decision.Reasons.Select(reason => new PlaybackReasonText(reason.ToString(), text.Display(reason))).ToList(),
            url,
            start.SessionId,
            start.Start.TotalSeconds,
            start.SessionError is { } error ? text.Display(error) : null));
    }

    internal static async Task<IResult> HlsFileAsync(
        Guid sessionId, string file, IStreamingSessions sessions, ICurrentUser user, HttpContext context, CancellationToken cancellationToken)
    {
        if (await sessions.GetFileAsync(sessionId, user.UserId, file, cancellationToken) is not { } path)
        {
            return Results.NotFound();
        }

        context.Response.Headers.CacheControl = "no-store";
        var contentType = file.EndsWith(".m3u8", StringComparison.Ordinal) ? "application/vnd.apple.mpegurl" : "video/mp4";
        return Results.File(path, contentType);
    }

    /// <summary>Intro/outro/özet işareti (İB 7.7); tür adı büyük/küçük harf duyarsız (<c>intro</c>, <c>outro</c>, <c>recap</c>).</summary>
    internal static async Task<IResult> SaveSegmentAsync(
        Guid fileId, string type, SegmentRequest request, MediaSegmentService segments, CancellationToken cancellationToken)
    {
        if (!TryParseSegment(type, out var segmentType) || !double.IsFinite(request.StartSeconds) || !double.IsFinite(request.EndSeconds)
            || request.EndSeconds > MaximumStartSeconds)
        {
            return Results.BadRequest();
        }

        var result = await segments.SaveAsync(
            fileId, segmentType, TimeSpan.FromSeconds(request.StartSeconds), TimeSpan.FromSeconds(request.EndSeconds), request.ApplyToSeason, cancellationToken);
        return SegmentResult(result);
    }

    internal static async Task<IResult> ClearSegmentAsync(Guid fileId, string type, MediaSegmentService segments, CancellationToken cancellationToken) =>
        TryParseSegment(type, out var segmentType) ? SegmentResult(await segments.ClearAsync(fileId, segmentType, cancellationToken)) : Results.BadRequest();

    private static bool TryParseSegment(string type, out MediaManager.Domain.Media.MediaSegmentType segmentType) =>
        Enum.TryParse(type, ignoreCase: true, out segmentType) && Enum.IsDefined(segmentType);

    /// <summary>Görünmeyen dosya 404; öğe görünür ama düzenleme yetkisi yoksa 403; geçersiz zaman 400.</summary>
    private static IResult SegmentResult(SegmentEditResult result) => result.Error switch
    {
        null => Results.Ok(new { affected = result.Affected }),
        SegmentEditError.NotFound => Results.NotFound(),
        SegmentEditError.Forbidden => Results.StatusCode(StatusCodes.Status403Forbidden),
        _ => Results.BadRequest(),
    };

    internal static IResult Ping(Guid sessionId, IStreamingSessions sessions, ICurrentUser user) =>
        sessions.Touch(sessionId, user.UserId) ? Results.NoContent() : Results.NotFound();

    internal static IResult Stop(Guid sessionId, IStreamingSessions sessions, ICurrentUser user)
    {
        sessions.Stop(sessionId, user.UserId);
        return Results.NoContent();
    }
}
