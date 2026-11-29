namespace MediaManager.Domain.Common;

/// <summary>
/// Bir iş kuralı ihlal edildiğinde fırlatılır. Mesaj teknik ayrıntı içerir (log için); kullanıcıya doğrudan
/// gösterilmez. Kullanıcıya yansıyan ihlaller <see cref="Code"/> taşır; arayüz kodu kendi diline çevirir (ADR-0031).
/// </summary>
public sealed class DomainException(string message, DomainErrorCode code = DomainErrorCode.Unspecified) : Exception(message)
{
    /// <summary>Kullanıcıya gösterilebilecek ihlalin türü; iç tutarlılık hatalarında <see cref="DomainErrorCode.Unspecified"/>.</summary>
    public DomainErrorCode Code { get; } = code;
}
