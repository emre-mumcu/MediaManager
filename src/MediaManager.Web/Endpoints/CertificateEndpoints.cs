using MediaManager.Infrastructure.Security;

namespace MediaManager.Web.Endpoints;

/// <summary>
/// <c>GET /certificate</c>: yerel kök sertifikanın açık anahtarı (ADR-0025 güncellemesi). Telefon ve diğer cihazlar bunu bir
/// kez güvenilir olarak ekler; sonra sunucuya uyarısız HTTPS ile bağlanır. Açık anahtar gizli değildir, bu yüzden oturum
/// istemez (cihaz henüz giriş yapamadan indirir). Özel anahtar hiçbir zaman sunulmaz.
/// </summary>
internal static class CertificateEndpoints
{
    internal const string Route = "/certificate";
    internal const string ContentType = "application/x-x509-ca-cert";

    public static IEndpointRouteBuilder MapCertificateEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet(Route, GetAuthority).AllowAnonymous();
        return endpoints;
    }

    internal static IResult GetAuthority(ServerCertificates certificates, IConfiguration configuration)
    {
        var productName = configuration["MediaManager:ProductName"] ?? string.Empty;
        var fileName = new string(productName.Where(char.IsAsciiLetterOrDigit).ToArray()) + "-ca.cer";
        return Results.File(certificates.GetAuthorityPublicCertificate(productName), ContentType, fileName);
    }
}
