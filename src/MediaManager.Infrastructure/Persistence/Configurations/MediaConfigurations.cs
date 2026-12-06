using MediaManager.Infrastructure.Identity;
using MediaManager.Domain.Artworks;
using MediaManager.Domain.Libraries;
using MediaManager.Domain.Media;
using MediaManager.Domain.Metadata;
using MediaManager.Domain.Photos;
using MediaManager.Domain.Playback;
using MediaManager.Infrastructure.Persistence.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MediaManager.Infrastructure.Persistence.Configurations;

/// <summary>Windows yolları büyük/küçük harf duyarsızdır; yol sütunları SQLite NOCASE ile karşılaştırılır.</summary>
internal static class PathCollation
{
    internal const string Name = "NOCASE";
}

internal sealed class MediaLibraryConfiguration : IEntityTypeConfiguration<MediaLibrary>
{
    public void Configure(EntityTypeBuilder<MediaLibrary> builder)
    {
        builder.ToTable("MediaLibrary");
        builder.HasKey(library => library.Id);
        builder.Property(library => library.Id).ValueGeneratedNever();
        builder.Property(library => library.Name).HasMaxLength(MediaLibrary.MaxNameLength).UseCollation(TurkishCollation.Name);
        builder.Property(library => library.NormalizedName).HasMaxLength(MediaLibrary.MaxNameLength * 2);
        builder.Property(library => library.Version).IsConcurrencyToken();
        builder.HasIndex(library => library.NormalizedName).IsUnique();

        builder.HasMany(library => library.Folders)
            .WithOne()
            .HasForeignKey(folder => folder.LibraryId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(library => library.Folders).HasField("_folders").UsePropertyAccessMode(PropertyAccessMode.Field);

        builder.HasMany<MediaItem>()
            .WithOne()
            .HasForeignKey(item => item.LibraryId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class LibraryFolderConfiguration : IEntityTypeConfiguration<LibraryFolder>
{
    public void Configure(EntityTypeBuilder<LibraryFolder> builder)
    {
        builder.ToTable("LibraryFolder");
        builder.HasKey(folder => folder.Id);
        builder.Property(folder => folder.Id).ValueGeneratedNever();
        builder.Property(folder => folder.Path).HasMaxLength(LibraryFolder.MaxPathLength).UseCollation(PathCollation.Name);
        builder.Property(folder => folder.StatusMessage).HasMaxLength(LibraryFolder.MaxStatusMessageLength);

        builder.HasIndex(folder => new { folder.LibraryId, folder.Path }).IsUnique();
        builder.HasIndex(folder => folder.Status);

        builder.HasMany<MediaFile>()
            .WithOne()
            .HasForeignKey(file => file.LibraryFolderId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class MediaItemConfiguration : IEntityTypeConfiguration<MediaItem>
{
    public void Configure(EntityTypeBuilder<MediaItem> builder)
    {
        builder.ToTable("MediaItem");
        builder.HasKey(item => item.Id);
        builder.Property(item => item.Id).ValueGeneratedNever();

        // ADR-0011: tek tablo, Kind discriminator.
        builder.HasDiscriminator(item => item.Kind)
            .HasValue<Movie>(MediaItemKind.Movie)
            .HasValue<Series>(MediaItemKind.Series)
            .HasValue<Season>(MediaItemKind.Season)
            .HasValue<Episode>(MediaItemKind.Episode)
            .HasValue<Video>(MediaItemKind.Video)
            .HasValue<Photo>(MediaItemKind.Photo);

        builder.Property(item => item.Title).HasMaxLength(MediaItem.MaxTitleLength);
        builder.Property(item => item.SortTitle).HasMaxLength(MediaItem.MaxTitleLength).UseCollation(TurkishCollation.Name);
        builder.Property(item => item.Version).IsConcurrencyToken();

        builder.HasIndex(item => new { item.LibraryId, item.Kind, item.SortTitle });
        builder.HasIndex(item => new { item.LibraryId, item.Kind, item.DateAdded }).IsDescending(false, false, true);
        builder.HasIndex(item => new { item.ParentId, item.IndexNumber });
        builder.HasIndex(item => item.SeriesId);
        builder.Property(item => item.DateTaken).HasConversion<LocalDateTimeConverter>();
        builder.HasIndex(item => new { item.LibraryId, item.DateTaken });
        builder.HasIndex(item => item.IsUnmatched).HasFilter("\"IsUnmatched\" = 1").HasDatabaseName("IX_MediaItem_Unmatched");

        // Sezon → dizi, bölüm → sezon, ekstra → film/dizi (Database-Design §3.3). Üst öğe silinince alt öğeler de silinir.
        builder.HasOne<MediaItem>().WithMany().HasForeignKey(item => item.ParentId).OnDelete(DeleteBehavior.Cascade);

        // Denormalize dizi bağlantısı; silme ParentId zinciriyle yürür (aynı ifadede biter, NoAction yeterli).
        builder.HasOne<MediaItem>().WithMany().HasForeignKey(item => item.SeriesId).OnDelete(DeleteBehavior.NoAction);

        builder.HasMany(item => item.Files)
            .WithOne()
            .HasForeignKey(file => file.MediaItemId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(item => item.Files).HasField("_files").UsePropertyAccessMode(PropertyAccessMode.Field);

        builder.HasMany<Artwork>()
            .WithOne()
            .HasForeignKey(artwork => artwork.MediaItemId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasMany<UserItemData>()
            .WithOne()
            .HasForeignKey(data => data.MediaItemId)
            .OnDelete(DeleteBehavior.Cascade);

        // Yerel metadata (İB 6.5a, Database-Design §3.5, ADR-0033).
        builder.Property(item => item.OriginalTitle).HasMaxLength(MediaItem.MaxTitleLength);
        builder.Property(item => item.Overview).HasMaxLength(MediaItem.MaxOverviewLength);
        builder.Property(item => item.OriginalLanguage).HasMaxLength(3);
        builder.Property(item => item.LockedFields).HasConversion<int>();

        builder.HasMany(item => item.Genres).WithMany().UsingEntity(
            "MediaItemGenre",
            right => right.HasOne(typeof(Genre)).WithMany().HasForeignKey("GenreId").OnDelete(DeleteBehavior.Cascade),
            left => left.HasOne(typeof(MediaItem)).WithMany().HasForeignKey("MediaItemId").OnDelete(DeleteBehavior.Cascade),
            join => join.HasIndex("GenreId"));
        builder.Navigation(item => item.Genres).HasField("_genres").UsePropertyAccessMode(PropertyAccessMode.Field);

        builder.HasMany(item => item.Tags).WithMany().UsingEntity(
            "MediaItemTag",
            right => right.HasOne(typeof(Tag)).WithMany().HasForeignKey("TagId").OnDelete(DeleteBehavior.Cascade),
            left => left.HasOne(typeof(MediaItem)).WithMany().HasForeignKey("MediaItemId").OnDelete(DeleteBehavior.Cascade),
            join => join.HasIndex("TagId"));
        builder.Navigation(item => item.Tags).HasField("_tags").UsePropertyAccessMode(PropertyAccessMode.Field);

        builder.HasMany(item => item.People).WithOne().HasForeignKey(link => link.MediaItemId).OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(item => item.People).HasField("_people").UsePropertyAccessMode(PropertyAccessMode.Field);

        builder.OwnsMany(item => item.Countries, country =>
        {
            country.ToTable("MediaItemCountry");
            country.WithOwner().HasForeignKey("MediaItemId");
            country.Property(c => c.Code).HasMaxLength(2);
            country.HasKey("MediaItemId", nameof(ItemCountry.Code));
            country.HasIndex(nameof(ItemCountry.Code));
        });
        builder.Navigation(item => item.Countries).HasField("_countries").UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}

internal sealed class MediaFileConfiguration : IEntityTypeConfiguration<MediaFile>
{
    public void Configure(EntityTypeBuilder<MediaFile> builder)
    {
        builder.ToTable("MediaFile");
        builder.HasKey(file => file.Id);
        builder.Property(file => file.Id).ValueGeneratedNever();
        builder.Property(file => file.RelativePath).HasMaxLength(MediaFile.MaxRelativePathLength).UseCollation(PathCollation.Name);
        builder.Property(file => file.Container).HasMaxLength(100);
        builder.Property(file => file.ProbeError).HasMaxLength(MediaFile.MaxProbeErrorLength);
        builder.Property(file => file.Fingerprint).HasMaxLength(MediaFile.MaxFingerprintLength);
        builder.Property(file => file.VersionLabel).HasMaxLength(MediaFile.MaxVersionLabelLength);
        builder.Property(file => file.EmbeddedTitle).HasMaxLength(MediaFile.MaxEmbeddedTextLength);
        builder.Property(file => file.EmbeddedGenres).HasMaxLength(MediaFile.MaxEmbeddedTextLength);
        builder.Property(file => file.EmbeddedOverview).HasMaxLength(MediaItem.MaxOverviewLength);

        builder.HasIndex(file => new { file.LibraryFolderId, file.RelativePath }).IsUnique();
        // (MediaItemId, State): "öğenin mevcut dosyası var mı" alt sorguları bu indeksi kullanır; yalnızca MediaItemId indeksiyle SQLite
        // State indeksini seçip her öğe için bütün mevcut dosyaları tarıyordu (İB 6.9 ölçümü: dizi kütüphanesi sayfası 4,5 sn).
        builder.HasIndex(file => new { file.MediaItemId, file.State });
        builder.HasIndex(file => file.State);

        // Taşınan dosya eşleştirmesi yalnızca kayıp dosyalarda aranır (ADR-0018).
        builder.HasIndex(file => file.Fingerprint).HasFilter("\"State\" = 2").HasDatabaseName("IX_MediaFile_Fingerprint_Missing");

        builder.HasMany<ExternalSubtitle>()
            .WithOne()
            .HasForeignKey(subtitle => subtitle.MediaFileId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasMany(file => file.Streams)
            .WithOne()
            .HasForeignKey(stream => stream.MediaFileId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(file => file.Streams).HasField("_streams").UsePropertyAccessMode(PropertyAccessMode.Field);

        builder.HasMany(file => file.Chapters)
            .WithOne()
            .HasForeignKey(chapter => chapter.MediaFileId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(file => file.Chapters).HasField("_chapters").UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}

internal sealed class MediaSegmentConfiguration : IEntityTypeConfiguration<MediaSegment>
{
    public void Configure(EntityTypeBuilder<MediaSegment> builder)
    {
        builder.ToTable("MediaSegment");
        builder.HasKey(segment => segment.Id);
        builder.Property(segment => segment.Id).ValueGeneratedNever();
        builder.Ignore(segment => segment.Start);
        builder.Ignore(segment => segment.End);
        builder.HasOne<MediaFile>().WithMany().HasForeignKey(segment => segment.MediaFileId).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(segment => new { segment.MediaFileId, segment.Type }).IsUnique();
    }
}

internal sealed class ChapterConfiguration : IEntityTypeConfiguration<Chapter>
{
    public void Configure(EntityTypeBuilder<Chapter> builder)
    {
        builder.ToTable("Chapter");
        builder.HasKey(chapter => chapter.Id);
        builder.Property(chapter => chapter.Id).ValueGeneratedNever();
        builder.Property(chapter => chapter.Title).HasMaxLength(Chapter.MaxTitleLength);
        builder.Ignore(chapter => chapter.Start);
        builder.HasIndex(chapter => new { chapter.MediaFileId, chapter.StartTicks });
    }
}

internal sealed class MediaStreamConfiguration : IEntityTypeConfiguration<MediaStream>
{
    public void Configure(EntityTypeBuilder<MediaStream> builder)
    {
        builder.ToTable("MediaStream");
        builder.HasKey(stream => stream.Id);
        builder.Property(stream => stream.Id).ValueGeneratedNever();
        builder.Property(stream => stream.Codec).HasMaxLength(50);
        builder.Property(stream => stream.Profile).HasMaxLength(100);
        builder.Property(stream => stream.Language).HasMaxLength(10);
        builder.Property(stream => stream.Title).HasMaxLength(200);
        builder.Property(stream => stream.ChannelLayout).HasMaxLength(50);
        builder.HasIndex(stream => new { stream.MediaFileId, stream.StreamIndex }).IsUnique();
    }
}

internal sealed class ArtworkConfiguration : IEntityTypeConfiguration<Artwork>
{
    public void Configure(EntityTypeBuilder<Artwork> builder)
    {
        builder.ToTable("Artwork");
        builder.HasKey(artwork => artwork.Id);
        builder.Property(artwork => artwork.Id).ValueGeneratedNever();
        builder.Property(artwork => artwork.CachePath).HasMaxLength(Artwork.MaxCachePathLength);
        builder.Property(artwork => artwork.SourceRelativePath).HasMaxLength(MediaFile.MaxRelativePathLength);
        builder.HasIndex(artwork => new { artwork.MediaItemId, artwork.Type }).IsUnique();
    }
}

internal sealed class UserItemDataConfiguration : IEntityTypeConfiguration<UserItemData>
{
    public void Configure(EntityTypeBuilder<UserItemData> builder)
    {
        builder.ToTable("UserItemData");
        builder.HasKey(data => new { data.UserId, data.MediaItemId });

        // "Devam Et" listesi (Database-Design §3.6).
        builder.HasIndex(data => new { data.UserId, data.LastPlayedAt }, "IX_UserItemData_ContinueWatching")
            .IsDescending(false, true)
            .HasFilter("\"PositionTicks\" > 0 AND \"IsPlayed\" = 0");

        // Favoriler, izleme listesi ve izleme geçmişi (İB 9.2, Database-Design §3.6).
        builder.HasIndex(data => new { data.UserId, data.FavoriteAddedAt }, "IX_UserItemData_Favorites")
            .HasFilter("\"IsFavorite\" = 1");
        builder.HasIndex(data => new { data.UserId, data.WatchlistAddedAt }, "IX_UserItemData_Watchlist")
            .HasFilter("\"InWatchlist\" = 1");
        builder.HasIndex(data => new { data.UserId, data.LastPlayedAt }, "IX_UserItemData_History")
            .IsDescending(false, true)
            .HasFilter("\"LastPlayedAt\" IS NOT NULL");

        // Kullanıcı silinince izleme verisi de silinir (İB 5.3, ADR-0032).
        builder.HasOne<ApplicationUser>().WithMany().HasForeignKey(data => data.UserId).OnDelete(DeleteBehavior.Cascade);
    }
}

/// <summary>Harici altyazılar (Database-Design §3.2). Aynı dosya bir videoya bir kez bağlanır.</summary>
internal sealed class ExternalSubtitleConfiguration : IEntityTypeConfiguration<ExternalSubtitle>
{
    public void Configure(EntityTypeBuilder<ExternalSubtitle> builder)
    {
        builder.ToTable("ExternalSubtitle");
        builder.HasKey(subtitle => subtitle.Id);
        builder.Property(subtitle => subtitle.Id).ValueGeneratedNever();
        builder.Property(subtitle => subtitle.RelativePath).HasMaxLength(MediaFile.MaxRelativePathLength).UseCollation(PathCollation.Name);
        builder.Property(subtitle => subtitle.Format).HasMaxLength(ExternalSubtitle.MaxFormatLength);
        builder.Property(subtitle => subtitle.Language).HasMaxLength(ExternalSubtitle.LanguageLength);
        builder.HasIndex(subtitle => new { subtitle.MediaFileId, subtitle.RelativePath }).IsUnique();
    }
}

internal sealed class PhotoMetadataConfiguration : IEntityTypeConfiguration<PhotoMetadata>
{
    public void Configure(EntityTypeBuilder<PhotoMetadata> builder)
    {
        builder.ToTable("PhotoMetadata");
        builder.HasKey(photo => photo.MediaItemId);
        builder.HasOne<MediaItem>().WithOne().HasForeignKey<PhotoMetadata>(photo => photo.MediaItemId).OnDelete(DeleteBehavior.Cascade);
        builder.Property(photo => photo.CameraMake).HasMaxLength(PhotoMetadata.MaxTextLength);
        builder.Property(photo => photo.CameraModel).HasMaxLength(PhotoMetadata.MaxTextLength);
        builder.Property(photo => photo.LensModel).HasMaxLength(PhotoMetadata.MaxTextLength);
        builder.Property(photo => photo.ExposureTime).HasMaxLength(PhotoMetadata.MaxTextLength);
        builder.Property(photo => photo.Format).HasMaxLength(PhotoMetadata.MaxFormatLength);
        builder.Property(photo => photo.TakenAtLocal).HasConversion<LocalDateTimeConverter>();
        builder.HasIndex(photo => photo.CameraModel);
    }
}
