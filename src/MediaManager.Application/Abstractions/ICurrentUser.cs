namespace MediaManager.Application.Abstractions;

/// <summary>
/// İsteği yapan kullanıcı. Phase 3'te kimlik doğrulama olmadığı için tek, sabit bir yerel geliştirme kullanıcısı
/// döner (Roadmap Phase 3); İB 5.3'te oturumdaki gerçek kullanıcıyla değiştirilir.
/// </summary>
public interface ICurrentUser
{
    Guid UserId { get; }
}
