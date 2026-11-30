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
