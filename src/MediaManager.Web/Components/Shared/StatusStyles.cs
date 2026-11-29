using MediaManager.Domain.Libraries;
using MediaManager.Domain.Operations;

namespace MediaManager.Web.Components.Shared;

/// <summary>Kaynak ve iş durumlarının görsel karşılığı (durum noktası, rozet). Metinler <c>EnumText</c>'ten gelir.</summary>
internal static class StatusStyles
{
    /// <summary><c>.mm-status-dot</c> değiştiricisi.</summary>
    public static string Dot(SourceStatus status) => status switch
    {
        SourceStatus.Online => "on",
        SourceStatus.AccessDenied => "err",
        _ => "off",
    };

    /// <summary>İş durumu rozeti (Bootstrap <c>text-bg-*</c>).</summary>
    public static string Badge(JobStatus status) => status switch
    {
        JobStatus.Running => "text-bg-primary",
        JobStatus.Succeeded => "text-bg-success",
        JobStatus.Failed => "text-bg-danger",
        JobStatus.Interrupted => "text-bg-warning",
        _ => "text-bg-secondary",
    };
}
