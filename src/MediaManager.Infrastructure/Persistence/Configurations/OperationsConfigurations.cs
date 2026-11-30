using MediaManager.Infrastructure.Identity;
using MediaManager.Domain.Operations;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MediaManager.Infrastructure.Persistence.Configurations;

internal sealed class ServerSettingConfiguration : IEntityTypeConfiguration<ServerSetting>
{
    public void Configure(EntityTypeBuilder<ServerSetting> builder)
    {
        builder.ToTable("ServerSetting");
        builder.HasKey(setting => setting.Key);
        builder.Property(setting => setting.Key).HasMaxLength(ServerSetting.MaxKeyLength);
        builder.Property(setting => setting.ValueJson).IsRequired();
        builder.Property(setting => setting.Version).IsConcurrencyToken();
    }
}

internal sealed class BackgroundJobConfiguration : IEntityTypeConfiguration<BackgroundJob>
{
    public void Configure(EntityTypeBuilder<BackgroundJob> builder)
    {
        builder.ToTable("BackgroundJob");
        builder.HasKey(job => job.Id);
        builder.Property(job => job.Id).ValueGeneratedNever();

        builder.HasOne<BackgroundJob>()
            .WithMany()
            .HasForeignKey(job => job.ParentJobId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(job => new { job.Status, job.Priority, job.CreatedAt });
        builder.HasIndex(job => new { job.Kind, job.TargetId });
        builder.HasIndex(job => job.ParentJobId);

        builder.HasOne<ApplicationUser>().WithMany().HasForeignKey(job => job.RequestedByUserId).OnDelete(DeleteBehavior.SetNull);
    }
}

internal sealed class AuditEntryConfiguration : IEntityTypeConfiguration<AuditEntry>
{
    public void Configure(EntityTypeBuilder<AuditEntry> builder)
    {
        builder.ToTable("AuditLog");
        builder.HasKey(entry => entry.Id);
        builder.Property(entry => entry.Id).ValueGeneratedNever();
        builder.Property(entry => entry.Action).HasMaxLength(AuditEntry.MaxActionLength);
        builder.Property(entry => entry.TargetType).HasMaxLength(AuditEntry.MaxTargetTypeLength);
        builder.Property(entry => entry.TargetId).HasMaxLength(AuditEntry.MaxTargetIdLength);
        builder.Property(entry => entry.IpAddress).HasMaxLength(AuditEntry.MaxIpAddressLength);

        builder.HasIndex(entry => entry.Timestamp).IsDescending();
        builder.HasIndex(entry => new { entry.UserId, entry.Timestamp }).IsDescending(false, true);
        builder.HasIndex(entry => entry.Action);

        // Denetim kaydı kullanıcı silinse de kalır; kimlik boşaltılır.
        builder.HasOne<ApplicationUser>().WithMany().HasForeignKey(entry => entry.UserId).OnDelete(DeleteBehavior.SetNull);
    }
}

/// <summary>Uygulama içi bildirimler (Database-Design §3.7). Kullanıcı silinince bildirimleri de silinir.</summary>
internal sealed class NotificationConfiguration : IEntityTypeConfiguration<Notification>
{
    public void Configure(EntityTypeBuilder<Notification> builder)
    {
        builder.ToTable("Notification");
        builder.HasKey(notification => notification.Id);
        builder.Property(notification => notification.Id).ValueGeneratedNever();
        builder.Property(notification => notification.MessageKey).HasMaxLength(Notification.MaxMessageKeyLength);
        builder.Property(notification => notification.ArgsJson).HasMaxLength(Notification.MaxArgsJsonLength);
        builder.Property(notification => notification.LinkUrl).HasMaxLength(Notification.MaxLinkUrlLength);
        builder.HasIndex(notification => new { notification.UserId, notification.ReadAt, notification.CreatedAt }).IsDescending(false, false, true);

        builder.HasOne<ApplicationUser>().WithMany().HasForeignKey(notification => notification.UserId).OnDelete(DeleteBehavior.Cascade);
    }
}
