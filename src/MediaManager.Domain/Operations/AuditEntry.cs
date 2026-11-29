using MediaManager.Domain.Common;

namespace MediaManager.Domain.Operations;

/// <summary>Denetim kaydını oluşturan taraf. Değerler veritabanında saklandığı için değiştirilmez.</summary>
public enum AuditActor
{
    User = 1,
    System = 2,
    Cli = 3,
}

/// <summary>
/// Değiştirilemez denetim kaydı (P0 §13, Database-Design §3.7). <see cref="DetailsJson"/> hassas veri içeremez
/// (CLAUDE.md §5); bunu sağlamak kaydı oluşturan servisin sorumluluğundadır.
/// </summary>
public sealed class AuditEntry
{
    public const int MaxActionLength = 100;
    public const int MaxTargetTypeLength = 50;
    public const int MaxTargetIdLength = 64;
    public const int MaxIpAddressLength = 45;

    private AuditEntry()
    {
        Action = string.Empty;
    }

    public Guid Id { get; private set; }

    public DateTime Timestamp { get; private set; }

    public Guid? UserId { get; private set; }

    public AuditActor Actor { get; private set; }

    /// <summary>Noktalı küçük harf eylem adı, ör. <c>auth.login.failed</c>.</summary>
    public string Action { get; private set; }

    public string? TargetType { get; private set; }

    public string? TargetId { get; private set; }

    public string? IpAddress { get; private set; }

    public string? DetailsJson { get; private set; }

    public static AuditEntry Create(
        AuditActor actor,
        string action,
        DateTime timestampUtc,
        Guid? userId = null,
        string? targetType = null,
        string? targetId = null,
        string? ipAddress = null,
        string? detailsJson = null)
    {
        Require(action, nameof(Action), MaxActionLength, required: true);
        Require(targetType, nameof(TargetType), MaxTargetTypeLength, required: false);
        Require(targetId, nameof(TargetId), MaxTargetIdLength, required: false);
        Require(ipAddress, nameof(IpAddress), MaxIpAddressLength, required: false);

        if (actor == AuditActor.User && userId is null)
        {
            throw new DomainException("Kullanıcı kaynaklı denetim kaydında kullanıcı kimliği zorunludur.");
        }

        return new AuditEntry
        {
            Id = Guid.CreateVersion7(),
            Timestamp = timestampUtc,
            Actor = actor,
            Action = action,
            UserId = userId,
            TargetType = targetType,
            TargetId = targetId,
            IpAddress = ipAddress,
            DetailsJson = detailsJson,
        };
    }

    private static void Require(string? value, string name, int maxLength, bool required)
    {
        if (required && string.IsNullOrWhiteSpace(value))
        {
            throw new DomainException($"{name} zorunludur.");
        }

        if (value is not null && value.Length > maxLength)
        {
            throw new DomainException($"{name} en fazla {maxLength} karakter olabilir.");
        }
    }
}
