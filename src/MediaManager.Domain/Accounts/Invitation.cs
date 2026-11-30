namespace MediaManager.Domain.Accounts;

/// <summary>
/// Tek kullanımlık, süreli davet (P0 §5, Architecture §5.6, Database-Design §3.1). Kodun kendisi saklanmaz; yalnızca
/// SHA-256 özeti tutulur. Rol, kütüphane erişimleri, ebeveyn kontrolü ve (FamilyAdmin oluşturduysa) yöneten kullanıcı
/// davet oluşturulurken belirlenir ve kayıtta yeni hesaba uygulanır.
/// </summary>
public sealed class Invitation
{
    public const int CodeHashLength = 64;
    public const int MaxRoleLength = 20;

    /// <summary>Varsayılan geçerlilik süresi.</summary>
    public static readonly TimeSpan DefaultLifetime = TimeSpan.FromDays(7);

    private Invitation()
    {
        CodeHash = string.Empty;
        Role = string.Empty;
        LibraryIds = [];
    }

    public Guid Id { get; private set; }

    /// <summary>Kodun SHA-256 özeti (küçük harf onaltılık).</summary>
    public string CodeHash { get; private set; }

    /// <summary>Yeni hesabın rolü (tanımlayıcı; ör. <c>User</c>).</summary>
    public string Role { get; private set; }

    public Guid CreatedByUserId { get; private set; }

    /// <summary>FamilyAdmin oluşturduysa yeni hesap ona bağlanır.</summary>
    public Guid? ManagedByUserId { get; private set; }

    /// <summary>Yeni hesaba verilecek kütüphane erişimleri. Kayıt anında artık var olmayanlar atlanır.</summary>
    public List<Guid> LibraryIds { get; private set; }

    /// <summary>Ebeveyn kontrolü: izin verilen en yüksek yaş sınırı; <c>null</c> sınırsız.</summary>
    public int? MaxContentRatingAge { get; private set; }

    public bool HideUnratedContent { get; private set; }

    public DateTime CreatedAt { get; private set; }

    public DateTime ExpiresAt { get; private set; }

    public DateTime? UsedAt { get; private set; }

    public Guid? UsedByUserId { get; private set; }

    public static Invitation Create(
        string codeHash,
        string role,
        Guid createdByUserId,
        Guid? managedByUserId,
        IEnumerable<Guid> libraryIds,
        int? maxContentRatingAge,
        bool hideUnratedContent,
        DateTime nowUtc,
        TimeSpan lifetime)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(codeHash);
        ArgumentException.ThrowIfNullOrWhiteSpace(role);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(lifetime, TimeSpan.Zero);

        return new Invitation
        {
            Id = Guid.CreateVersion7(),
            CodeHash = codeHash,
            Role = role,
            CreatedByUserId = createdByUserId,
            ManagedByUserId = managedByUserId,
            LibraryIds = libraryIds.Distinct().ToList(),
            MaxContentRatingAge = maxContentRatingAge,
            HideUnratedContent = hideUnratedContent,
            CreatedAt = nowUtc,
            ExpiresAt = nowUtc + lifetime,
        };
    }

    /// <summary>Kullanılmamış ve süresi dolmamış.</summary>
    public bool IsUsable(DateTime nowUtc) => UsedAt is null && nowUtc < ExpiresAt;

    /// <summary>Daveti kullanılmış olarak işaretler; kullanılamaz durumdaysa <see langword="false"/>.</summary>
    public bool TryUse(Guid userId, DateTime nowUtc)
    {
        if (!IsUsable(nowUtc))
        {
            return false;
        }

        UsedAt = nowUtc;
        UsedByUserId = userId;
        return true;
    }
}
