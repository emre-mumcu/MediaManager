using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Unicode;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace MediaManager.Web.Health;

/// <summary>
/// <c>/health</c> için teknik JSON çıktısı. Yönetim panelindeki görsel sunucu bilgisi sayfası Phase 10'da gelir.
/// İstisna ayrıntıları yazılmaz (CLAUDE.md §4: kullanıcıya stack trace gösterilmez).
/// </summary>
internal static class HealthReportWriter
{
    // Türkçe karakterler kaçışlanmadan yazılır; HTML'e duyarlı karakterler (<, >, &, ') yine kaçışlanır.
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.Create(UnicodeRanges.All),
    };

    public static Task WriteAsync(HttpContext context, HealthReport report)
    {
        var payload = new
        {
            status = report.Status.ToString(),
            totalDurationMs = Math.Round(report.TotalDuration.TotalMilliseconds),
            checks = report.Entries.ToDictionary(
                entry => entry.Key,
                entry => new
                {
                    status = entry.Value.Status.ToString(),
                    description = entry.Value.Description,
                    data = entry.Value.Data,
                }),
        };

        context.Response.ContentType = "application/json; charset=utf-8";
        return context.Response.WriteAsync(JsonSerializer.Serialize(payload, JsonOptions));
    }
}
