using MediaManager.Application.Abstractions;
using MediaManager.Application.Security;
using MediaManager.Application.Users;
using Microsoft.Extensions.Caching.Memory;

namespace MediaManager.Testing;

/// <summary>
/// Servis testleri için <see cref="MediaAccess"/> örnekleri (İB 5.4). Erişim kurallarını sınamayan testler
/// <see cref="Administrator"/> ile bütün kütüphanelere erişir.
/// </summary>
public static class TestAccess
{
    /// <summary>Bütün kütüphanelere erişen ve onları yöneten kullanıcı.</summary>
    public static MediaAccess Administrator(IMediaDbContext db, Guid? userId = null) =>
        For(db, userId ?? Guid.CreateVersion7(), new AccessProfile([AppRoles.Admin], null, false));

    /// <summary>Verilen profille çalışan erişim; <paramref name="profile"/> <c>null</c> ise hesap yok veya pasif sayılır.</summary>
    public static MediaAccess For(IMediaDbContext db, Guid userId, AccessProfile? profile) =>
        new(db, new FixedCurrentUser(userId), new FixedAccessProfiles(profile), new MemoryCache(new MemoryCacheOptions()));

    /// <summary>Yalnızca <see cref="IUserAccounts.GetAccessProfileAsync"/> desteklenir.</summary>
    private sealed class FixedAccessProfiles(AccessProfile? profile) : IUserAccounts
    {
        public Task<AccessProfile?> GetAccessProfileAsync(Guid userId, CancellationToken cancellationToken) => Task.FromResult(profile);

        public Task<bool> AnyAsync(CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<AccountResult> CreateAsync(NewUserAccount account, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<Guid?> FirstInRoleAsync(string role, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<IReadOnlyList<AccountError>> ChangePasswordAsync(Guid userId, string currentPassword, string newPassword, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<IReadOnlyList<UserAccountInfo>> ListAsync(CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<UserAccountInfo?> FindAsync(Guid userId, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<UserAccountInfo?> FindByUserNameAsync(string userName, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<IReadOnlyList<AccountError>> UpdateAsync(Guid userId, UserAccountUpdate update, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<IReadOnlyList<AccountError>> SetTemporaryPasswordAsync(Guid userId, string password, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task DeleteAsync(Guid userId, CancellationToken cancellationToken) => throw new NotSupportedException();
    }
}
