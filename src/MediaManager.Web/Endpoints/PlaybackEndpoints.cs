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
internal sealed record PlaybackStartRequest(
    Guid? FileId,
    IReadOnlyList<string>? Containers,
    IReadOnlyList<string>? Video,
    IReadOnlyList<string>? Audio,
    bool AdaptiveStreaming,
    int? AudioStreamIndex,
    int? SubtitleStreamIndex);

/// <summary>Gerekçe: kod ve kullanıcının dilinde metin.</summary>
internal sealed record PlaybackReasonText(string Code, string Text);

/// <summary>Karar; DirectPlay'de <c>StreamUrl</c> doludur. DirectStream ve Transcode akışları İB 7.4–7.5'te eklenir.</summary>
internal sealed record PlaybackStartResponse(Guid FileId, string Method, IReadOnlyList<PlaybackReasonText> Reasons, string? StreamUrl);

/// <summary>
/// <c>POST /api/playback/{itemId}/start</c> (İB 7.2). Durum değiştiren JS API'si olduğu için <c>X-MM-Request: 1</c> başlığı zorunludur
/// (Risks.md S10). Öğe kullanıcıya görünmüyorsa veya oynatılabilir dosyası yoksa 404 (ADR-0015).
/// </summary>
internal static class PlaybackEndpoints
{
    public static IEndpointRouteBuilder MapPlaybackEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapPost("/api/playback/{itemId:guid}/start", StartAsync).RequireClientHeader();
        return endpoints;
    }

    internal static async Task<IResult> StartAsync(
        Guid itemId, PlaybackStartRequest request, PlaybackStartService playback, IStringLocalizer<EnumText> text, CancellationToken cancellationToken)
    {
        var client = ClientProfile.From(request.Containers, request.Video, request.Audio, request.AdaptiveStreaming);
        var start = await playback.StartAsync(itemId, request.FileId, client, request.AudioStreamIndex, request.SubtitleStreamIndex, cancellationToken);
        if (start is null)
        {
            return Results.NotFound();
        }

        var decision = start.Decision;
        return Results.Ok(new PlaybackStartResponse(
            start.FileId,
            decision.Method.ToString(),
            decision.Reasons.Select(reason => new PlaybackReasonText(reason.ToString(), text.Display(reason))).ToList(),
            decision.Method == PlaybackMethod.DirectPlay ? $"api/stream/{start.FileId}" : null));
    }
}
