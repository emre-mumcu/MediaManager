using MediaManager.Application.Abstractions;
using MediaManager.Web.Logging;
using MediaManager.Web.Security;

namespace MediaManager.Web.Endpoints;

/// <summary><c>GET /admin/logs/{name}</c>: log dosyasını indirir (İB 10.3; yalnızca SuperAdmin/Admin). Yazılmakta olan dosya da okunabilir.</summary>
internal static class AdminEndpoints
{
    public static IEndpointRouteBuilder MapAdminEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/admin/logs/{name}", DownloadLog).RequireAuthorization(AuthenticationSetup.AdministratorPolicy);
        return endpoints;
    }

    internal static IResult DownloadLog(string name, AppPaths paths)
    {
        if (LogFiles.Resolve(paths, name) is not { } path)
        {
            return Results.NotFound();
        }

        var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        return Results.File(stream, "text/plain; charset=utf-8", name);
    }
}
