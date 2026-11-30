using MediaManager.Domain.Accounts;
using MediaManager.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MediaManager.Infrastructure.Persistence.Configurations;

/// <summary>Sunucu tarafı oturumlar (Database-Design §3.1, ADR-0014).</summary>
internal sealed class UserSessionConfiguration : IEntityTypeConfiguration<UserSession>
{
    public void Configure(EntityTypeBuilder<UserSession> builder)
    {
        builder.ToTable("UserSession");
        builder.HasKey(session => session.Id);
        builder.Property(session => session.Id).ValueGeneratedNever();
        builder.Property(session => session.IpAddress).HasMaxLength(UserSession.MaxIpAddressLength);
        builder.HasIndex(session => new { session.UserId, session.RevokedAt });

        builder.HasOne<ApplicationUser>().WithMany().HasForeignKey(session => session.UserId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<UserDevice>().WithMany().HasForeignKey(session => session.DeviceId).OnDelete(DeleteBehavior.SetNull);
    }
}

/// <summary>Kullanıcı cihazları (Database-Design §3.1).</summary>
internal sealed class UserDeviceConfiguration : IEntityTypeConfiguration<UserDevice>
{
    public void Configure(EntityTypeBuilder<UserDevice> builder)
    {
        builder.ToTable("UserDevice");
        builder.HasKey(device => device.Id);
        builder.Property(device => device.Id).ValueGeneratedNever();
        builder.Property(device => device.Name).HasMaxLength(UserDevice.MaxNameLength);
        builder.HasIndex(device => device.UserId);

        builder.HasOne<ApplicationUser>().WithMany().HasForeignKey(device => device.UserId).OnDelete(DeleteBehavior.Cascade);
    }
}

/// <summary>Kullanıcının erişebildiği kütüphaneler (Database-Design §3.1, ADR-0015).</summary>
internal sealed class UserLibraryAccessConfiguration : IEntityTypeConfiguration<UserLibraryAccess>
{
    public void Configure(EntityTypeBuilder<UserLibraryAccess> builder)
    {
        builder.ToTable("UserLibraryAccess");
        builder.HasKey(access => new { access.UserId, access.LibraryId });
        builder.HasIndex(access => access.LibraryId);

        builder.HasOne<ApplicationUser>().WithMany().HasForeignKey(access => access.UserId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<Domain.Libraries.MediaLibrary>().WithMany().HasForeignKey(access => access.LibraryId).OnDelete(DeleteBehavior.Cascade);
    }
}

/// <summary>
/// Davetler (Database-Design §3.1, Architecture §5.6). Kütüphane listesi JSON sütununda tutulur (<c>LibraryIdsJson</c>).
/// <c>UsedAt</c> eşzamanlılık damgasıdır: aynı kod iki kez aynı anda kullanılamaz.
/// </summary>
internal sealed class InvitationConfiguration : IEntityTypeConfiguration<Invitation>
{
    public void Configure(EntityTypeBuilder<Invitation> builder)
    {
        builder.ToTable("Invitation");
        builder.HasKey(invitation => invitation.Id);
        builder.Property(invitation => invitation.Id).ValueGeneratedNever();
        builder.Property(invitation => invitation.CodeHash).HasMaxLength(Invitation.CodeHashLength);
        builder.HasIndex(invitation => invitation.CodeHash).IsUnique();
        builder.Property(invitation => invitation.Role).HasMaxLength(Invitation.MaxRoleLength);
        builder.PrimitiveCollection(invitation => invitation.LibraryIds).HasColumnName("LibraryIdsJson");
        builder.Property(invitation => invitation.UsedAt).IsConcurrencyToken();
        builder.HasIndex(invitation => invitation.CreatedByUserId);

        builder.HasOne<ApplicationUser>().WithMany().HasForeignKey(invitation => invitation.CreatedByUserId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<ApplicationUser>().WithMany().HasForeignKey(invitation => invitation.ManagedByUserId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<ApplicationUser>().WithMany().HasForeignKey(invitation => invitation.UsedByUserId).OnDelete(DeleteBehavior.SetNull);
    }
}
