namespace MediaManager.Domain.Accounts;

/// <summary>
/// Kullanıcının erişebildiği kütüphane (Database-Design §3.1, ADR-0015). SuperAdmin ve Admin bütün kütüphanelere erişir;
/// diğer roller yalnızca burada kayıtlı kütüphanelere.
/// </summary>
public sealed class UserLibraryAccess
{
    private UserLibraryAccess()
    {
    }

    public UserLibraryAccess(Guid userId, Guid libraryId, DateTime grantedAtUtc)
    {
        UserId = userId;
        LibraryId = libraryId;
        GrantedAt = grantedAtUtc;
    }

    public Guid UserId { get; private set; }

    public Guid LibraryId { get; private set; }

    public DateTime GrantedAt { get; private set; }
}
