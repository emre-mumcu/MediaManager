namespace MediaManager.Domain.Common;

/// <summary>Bir iş kuralı ihlal edildiğinde fırlatılır. Mesaj teknik ayrıntı içerir; kullanıcıya doğrudan gösterilmez.</summary>
public sealed class DomainException(string message) : Exception(message);
