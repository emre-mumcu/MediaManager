using MediaManager.Application.Users;
using MediaManager.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MediaManager.Infrastructure.Persistence.Configurations;

/// <summary>Identity tablolarına eklenen sütunlar (Database-Design §3.1).</summary>
internal sealed class ApplicationUserConfiguration : IEntityTypeConfiguration<ApplicationUser>
{
    public void Configure(EntityTypeBuilder<ApplicationUser> builder)
    {
        builder.Property(user => user.Id).ValueGeneratedNever();
        builder.Property(user => user.UserName).HasMaxLength(ApplicationUser.MaxUserNameLength);
        builder.Property(user => user.NormalizedUserName).HasMaxLength(ApplicationUser.MaxUserNameLength * 2);
        builder.Property(user => user.DisplayName).HasMaxLength(ApplicationUser.MaxDisplayNameLength).IsRequired();
        builder.Property(user => user.AvatarPath).HasMaxLength(Domain.Libraries.LibraryFolder.MaxPathLength);
        builder.Property(user => user.PreferredCulture).HasMaxLength(ApplicationUser.MaxCultureLength)
            .HasDefaultValue(ApplicationUser.DefaultCulture);
        builder.Property(user => user.PreferredAudioLanguage).HasMaxLength(ApplicationUser.MaxLanguageLength);
        builder.Property(user => user.PreferredSubtitleLanguage).HasMaxLength(ApplicationUser.MaxLanguageLength + 1);
        builder.Property(user => user.IsActive).HasDefaultValue(true);
        builder.Property(user => user.CanTranscode).HasDefaultValue(true);
        builder.Property(user => user.LockoutEnd).HasConversion(new UtcDateTimeOffsetConverter());

        builder.HasOne<ApplicationUser>()
            .WithMany()
            .HasForeignKey(user => user.ManagedByUserId)
            .OnDelete(DeleteBehavior.SetNull);
    }
}

/// <summary>
/// Sabit roller migration ile tohumlanır (Architecture §5.5). Kimlikler ve eşzamanlılık damgaları sabittir; aksi halde
/// model her derlemede değişmiş görünür.
/// </summary>
internal sealed class RoleConfiguration : IEntityTypeConfiguration<IdentityRole<Guid>>
{
    internal static readonly IReadOnlyDictionary<string, Guid> RoleIds = new Dictionary<string, Guid>(StringComparer.Ordinal)
    {
        [AppRoles.SuperAdmin] = new("019a0000-0000-7000-8000-0000000000a1"),
        [AppRoles.Admin] = new("019a0000-0000-7000-8000-0000000000a2"),
        [AppRoles.FamilyAdmin] = new("019a0000-0000-7000-8000-0000000000a3"),
        [AppRoles.User] = new("019a0000-0000-7000-8000-0000000000a4"),
        [AppRoles.Child] = new("019a0000-0000-7000-8000-0000000000a5"),
    };

    public void Configure(EntityTypeBuilder<IdentityRole<Guid>> builder)
    {
        var normalizer = new TurkishLookupNormalizer();
        builder.HasData(AppRoles.All.Select(name => new IdentityRole<Guid>
        {
            Id = RoleIds[name],
            Name = name,
            NormalizedName = normalizer.NormalizeName(name),
            ConcurrencyStamp = RoleIds[name].ToString("N"),
        }));
    }
}
