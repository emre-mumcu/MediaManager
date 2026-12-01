using MediaManager.Domain.Media;
using MediaManager.Domain.Metadata;
using MediaManager.Infrastructure.Persistence.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MediaManager.Infrastructure.Persistence.Configurations;

/// <summary>Tür (Database-Design §3.5). Ad Türkçe sırayla listelenir; tekillik katlanmış ad üzerindendir.</summary>
internal sealed class GenreConfiguration : IEntityTypeConfiguration<Genre>
{
    public void Configure(EntityTypeBuilder<Genre> builder) => NamedEntityMapping.Configure(builder, "Genre", unique: true);
}

internal sealed class TagConfiguration : IEntityTypeConfiguration<Tag>
{
    public void Configure(EntityTypeBuilder<Tag> builder) => NamedEntityMapping.Configure(builder, "Tag", unique: true);
}

/// <summary>Kişi: aynı adlı farklı kişilere izin verilir (benzersiz değil).</summary>
internal sealed class PersonConfiguration : IEntityTypeConfiguration<Person>
{
    public void Configure(EntityTypeBuilder<Person> builder) => NamedEntityMapping.Configure(builder, "Person", unique: false);
}

internal sealed class CollectionConfiguration : IEntityTypeConfiguration<Collection>
{
    public void Configure(EntityTypeBuilder<Collection> builder) => NamedEntityMapping.Configure(builder, "Collection", unique: true);
}

internal sealed class CollectionItemConfiguration : IEntityTypeConfiguration<CollectionItem>
{
    public void Configure(EntityTypeBuilder<CollectionItem> builder)
    {
        builder.ToTable("CollectionItem");
        builder.HasKey(item => new { item.CollectionId, item.MediaItemId });
        builder.HasIndex(item => item.MediaItemId);
        builder.HasOne<Collection>().WithMany().HasForeignKey(item => item.CollectionId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<MediaItem>().WithMany().HasForeignKey(item => item.MediaItemId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class MediaPersonConfiguration : IEntityTypeConfiguration<MediaPerson>
{
    public void Configure(EntityTypeBuilder<MediaPerson> builder)
    {
        builder.ToTable("MediaPerson");
        builder.HasKey(link => link.Id);
        builder.Property(link => link.Id).ValueGeneratedNever();
        builder.Property(link => link.CharacterName).HasMaxLength(MediaPerson.MaxCharacterLength);
        builder.HasIndex(link => link.PersonId);
        builder.HasIndex(link => new { link.MediaItemId, link.SortOrder });
        builder.HasOne<Person>().WithMany().HasForeignKey(link => link.PersonId).OnDelete(DeleteBehavior.Cascade);
    }
}

/// <summary>Ortak ad eşlemesi: ad <c>MM_TR</c> ile sıralanır, katlanmış ad indekslenir.</summary>
internal static class NamedEntityMapping
{
    public static void Configure<T>(EntityTypeBuilder<T> builder, string table, bool unique)
        where T : NamedEntity
    {
        builder.ToTable(table);
        builder.HasKey(entity => entity.Id);
        builder.Property(entity => entity.Id).ValueGeneratedNever();
        builder.Property(entity => entity.Name).HasMaxLength(NamedEntity.MaxNameLength).UseCollation(TurkishCollation.Name);
        builder.Property(entity => entity.NormalizedName).HasMaxLength(NamedEntity.MaxNameLength);
        var index = builder.HasIndex(entity => entity.NormalizedName);
        if (unique)
        {
            index.IsUnique();
        }
    }
}
