using MediaManager.Domain.Libraries;
using MediaManager.Domain.Media;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MediaManager.Infrastructure.Persistence.Configurations;

/// <summary>
/// Yaş sınırları (Database-Design §3.5). Migration ile sabit kimliklerle tohumlanır: 0+, 7+, 13+, 16+, 18+.
/// Öğe ve kütüphaneden yaş sınırına bağlar SetNull'dır.
/// </summary>
internal sealed class ContentRatingConfiguration : IEntityTypeConfiguration<ContentRating>
{
    internal static readonly ContentRating[] Seed =
    [
        new(new Guid("019a0000-0000-7000-8000-0000000000b0"), "0+", 0, 0),
        new(new Guid("019a0000-0000-7000-8000-0000000000b7"), "7+", 7, 1),
        new(new Guid("019a0000-0000-7000-8000-0000000000bd"), "13+", 13, 2),
        new(new Guid("019a0000-0000-7000-8000-0000000000c0"), "16+", 16, 3),
        new(new Guid("019a0000-0000-7000-8000-0000000000c2"), "18+", 18, 4),
    ];

    public void Configure(EntityTypeBuilder<ContentRating> builder)
    {
        builder.ToTable("ContentRating");
        builder.HasKey(rating => rating.Id);
        builder.Property(rating => rating.Id).ValueGeneratedNever();
        builder.Property(rating => rating.Code).HasMaxLength(ContentRating.MaxCodeLength);
        builder.HasIndex(rating => rating.Code).IsUnique();
        builder.HasData(Seed);
    }
}

internal sealed class MediaItemRatingConfiguration : IEntityTypeConfiguration<MediaItem>
{
    public void Configure(EntityTypeBuilder<MediaItem> builder) =>
        builder.HasOne<ContentRating>().WithMany().HasForeignKey(item => item.ContentRatingId).OnDelete(DeleteBehavior.SetNull);
}

internal sealed class MediaLibraryRatingConfiguration : IEntityTypeConfiguration<MediaLibrary>
{
    public void Configure(EntityTypeBuilder<MediaLibrary> builder) =>
        builder.HasOne<ContentRating>().WithMany().HasForeignKey(library => library.DefaultContentRatingId).OnDelete(DeleteBehavior.SetNull);
}
