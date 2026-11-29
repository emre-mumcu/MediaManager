namespace MediaManager.Application.Setup;

/// <summary>
/// Phase 3–5.2'de kimlik doğrulama yokken kullanılan geçici yerel kullanıcının sabit kimliği. Bu kimliğe yazılmış izleme
/// verisi ilk SuperAdmin'e aktarılır (kurulumda veya P5_3 migration'ında); başka hiçbir yerde kullanılmaz.
/// </summary>
public static class LegacyDevelopmentUser
{
    public static readonly Guid Id = new("019a0000-0000-7000-8000-000000000001");
}
