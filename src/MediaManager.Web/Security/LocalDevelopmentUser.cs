using MediaManager.Application.Abstractions;

namespace MediaManager.Web.Security;

/// <summary>
/// <b>Geçici (Phase 3):</b> kimlik doğrulama gelene kadar bütün istekler tek bir yerel kullanıcıya aittir.
/// Uygulama bu fazda yalnızca bu bilgisayardan erişilebilir (ADR-0025). İB 5.3'te kaldırılır ve bu kullanıcıya
/// yazılmış izleme verisi ilk SuperAdmin'e aktarılır.
/// </summary>
internal sealed class LocalDevelopmentUser : ICurrentUser
{
    /// <summary>Sabit kimlik; İB 5.3'teki veri aktarımı bu değeri arar.</summary>
    internal static readonly Guid Id = new("019a0000-0000-7000-8000-000000000001");

    public Guid UserId => Id;
}
