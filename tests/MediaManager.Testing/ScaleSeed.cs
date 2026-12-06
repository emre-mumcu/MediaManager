using MediaManager.Domain.Libraries;
using MediaManager.Domain.Media;
using MediaManager.Domain.Metadata;
using MediaManager.Domain.Photos;
using MediaManager.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace MediaManager.Testing;

/// <summary>Sentetik veri miktarı; <see cref="Target"/> P0 §15 hedef ölçeğidir. Fotoğraflar varsayılan olarak üretilmez.</summary>
public sealed record ScaleSeedOptions
{
    public int Movies { get; init; } = 10_000;

    public int Series { get; init; } = 500;

    public int SeasonsPerSeries { get; init; } = 5;

    public int EpisodesPerSeason { get; init; } = 20;

    /// <summary>Fotoğraf sayısı (İB 11.1); ayrı bir Photos kütüphanesine, EXIF tarihleriyle yazılır.</summary>
    public int Photos { get; init; }

    /// <summary>Toplam kişi havuzu; her filme üç kişi atanır.</summary>
    public int People { get; init; } = 3_000;

    /// <summary>Rastgele sayı tohumu; aynı tohum aynı veriyi üretir.</summary>
    public int Seed { get; init; } = 42;

    /// <summary>Hedef ölçek: 10.000 film, 500 dizide 50.000 bölüm, 100.000 fotoğraf.</summary>
    public static ScaleSeedOptions Target { get; } = new() { Photos = 100_000 };
}

/// <summary>Üretilen kütüphaneler ve sayılar.</summary>
public sealed record ScaleSeedResult(Guid MoviesLibraryId, Guid ShowsLibraryId, int Movies, int Episodes, int Items, Guid? PhotosLibraryId = null);

/// <summary>
/// Hedef ölçek seed aracı (Risks P12, İB 6.8): veritabanını dosya gerektirmeyen sentetik kayıtlarla doldurur (film, dizi, sezon,
/// bölüm, dosya ve probe kaydı, tür, etiket, kişi). Performans testleri (Phase 11) bu veriyle çalışır. Disk dosyası oluşturmaz;
/// kayıtlı klasör yolları sahtedir ve hiçbir zaman okunmaz.
/// </summary>
public static class ScaleSeed
{
    private const int BatchSize = 2_000;

    private static readonly DateTime Now = new(2026, 12, 1, 12, 0, 0, DateTimeKind.Utc);

    private static readonly string[] Words =
    [
        "Gece", "Şehir", "Işık", "Çığlık", "Ölüm", "Güneş", "Ağaç", "İz", "Deniz", "Yol", "Sessiz", "Kırmızı", "Uzak", "Son", "Büyük",
        "Gölge", "Rüzgâr", "Ateş", "Kış", "Yaz", "Dağ", "Öykü", "Sır", "Çöl", "Ada", "The", "Last", "Night", "River", "Empire",
    ];

    private static readonly string[] GenreNames =
        ["Dram", "Komedi", "Bilim Kurgu", "Gerilim", "Korku", "Belgesel", "Animasyon", "Aksiyon", "Macera", "Romantik", "Suç", "Fantastik"];

    private static readonly string[] TagNames = ["Klasik", "Aile", "Ödüllü", "Uzun", "Kısa", "Hafta sonu", "Yeniden izle", "4K"];

    /// <param name="context">Migration'ları uygulanmış, boş veritabanı.</param>
    /// <param name="options">Veri miktarı.</param>
    /// <param name="cancellationToken">İptal.</param>
    public static async Task<ScaleSeedResult> SeedAsync(MediaDbContext context, ScaleSeedOptions options, CancellationToken cancellationToken)
    {
        var random = new Random(options.Seed);
        context.ChangeTracker.AutoDetectChangesEnabled = false;

        var movies = MediaLibrary.Create("Ölçek Filmler", LibraryKind.Movies, Now);
        var movieFolder = movies.AddFolder(@"Z:\Olcek\Filmler", Now);
        movieFolder.UpdateStatus(SourceStatus.Online, Now);
        var shows = MediaLibrary.Create("Ölçek Diziler", LibraryKind.TvShows, Now);
        var showFolder = shows.AddFolder(@"Z:\Olcek\Diziler", Now);
        showFolder.UpdateStatus(SourceStatus.Online, Now);
        context.MediaLibraries.AddRange(movies, shows);
        context.Genres.AddRange(GenreNames.Select(name => new Genre(name)));
        context.Tags.AddRange(TagNames.Select(name => new Tag(name)));
        context.People.AddRange(Enumerable.Range(1, options.People).Select(i => new Person($"{Pick(random)} {Pick(random)} {i}")));
        await FlushAsync(context, cancellationToken);

        var items = 0;
        var pending = new List<MediaItem>(BatchSize);
        var names = await NamesAsync(context, cancellationToken);
        for (var i = 1; i <= options.Movies; i++)
        {
            var year = 1950 + random.Next(76);
            var movie = new Movie(movies.Id, $"{Pick(random)} {Pick(random)} {i}", year, Now.AddMinutes(-i));
            movie.AddFile(movieFolder.Id, $@"{movie.Title} ({year})\{movie.Title} ({year}).mkv", 4_000_000_000, Now)
                .RecordProbe("matroska,webm", TimeSpan.FromMinutes(80 + random.Next(80)), null, [new MediaStream(0, MediaStreamType.Video, "h264")], Now);
            movie.SetGenres([names.Genres[random.Next(names.Genres.Count)], names.Genres[random.Next(names.Genres.Count)]], Now);
            movie.SetTags([names.Tags[random.Next(names.Tags.Count)]], Now);
            movie.SetPeople(Enumerable.Range(0, 3).Select(n => (names.People[random.Next(names.People.Count)], n == 0 ? PersonRole.Director : PersonRole.Actor, (string?)null))
                .DistinctBy(p => p.Item1.Id), Now);
            pending.Add(movie);
            if (pending.Count >= BatchSize)
            {
                items += await SaveAsync(context, pending, cancellationToken);
                names = await NamesAsync(context, cancellationToken);
            }
        }

        var episodes = 0;
        for (var s = 1; s <= options.Series; s++)
        {
            var series = new Series(shows.Id, $"{Pick(random)} {Pick(random)} Dizi {s}", 1990 + random.Next(36), Now.AddHours(-s));
            series.SetGenres([names.Genres[random.Next(names.Genres.Count)]], Now);
            pending.Add(series);
            for (var seasonNumber = 1; seasonNumber <= options.SeasonsPerSeries; seasonNumber++)
            {
                var season = new Season(shows.Id, series.Id, seasonNumber, Now);
                pending.Add(season);
                for (var e = 1; e <= options.EpisodesPerSeason; e++)
                {
                    var episode = new Episode(shows.Id, series.Id, season.Id, e, null, null, $"Bölüm {e}", Now);
                    episode.AddFile(showFolder.Id, $@"{series.Title}\Season {seasonNumber:00}\S{seasonNumber:00}E{e:00}.mkv", 1_000_000_000, Now)
                        .RecordProbe("matroska,webm", TimeSpan.FromMinutes(45), null, [new MediaStream(0, MediaStreamType.Video, "h264")], Now);
                    pending.Add(episode);
                    episodes++;
                }
            }

            if (pending.Count >= BatchSize)
            {
                items += await SaveAsync(context, pending, cancellationToken);
                names = await NamesAsync(context, cancellationToken);
            }
        }

        items += await SaveAsync(context, pending, cancellationToken);

        Guid? photosLibraryId = null;
        if (options.Photos > 0)
        {
            var photos = MediaLibrary.Create("Ölçek Fotoğraflar", LibraryKind.Photos, Now);
            var photoFolder = photos.AddFolder(@"Z:\Olcek\Fotograflar", Now);
            photoFolder.UpdateStatus(SourceStatus.Online, Now);
            context.MediaLibraries.Add(photos);
            await FlushAsync(context, cancellationToken);
            photosLibraryId = photos.Id;
            for (var p = 1; p <= options.Photos; p++)
            {
                // Yaklaşık 15 yıla yayılan çekim tarihleri (zaman çizelgesi gruplaması için).
                var taken = new DateTime(2010, 1, 1, 9, 0, 0).AddMinutes(p * 79L + random.Next(60));
                var photo = new Photo(photos.Id, $"IMG_{p:000000}", Now);
                photo.AddFile(photoFolder.Id, $@"{taken:yyyy}\{taken:MM}\IMG_{p:000000}.jpg", 4_000_000, Now);
                photo.SetDateTaken(taken);
                var metadata = new PhotoMetadata(photo.Id, "jpeg", isSupported: true);
                metadata.Update(new PhotoInfo(4000, 3000, 1, taken, TakenAtSource.Exif, "Canon", "Canon EOS R6"));
                context.MediaItems.Add(photo);
                context.PhotoMetadata.Add(metadata);
                if (p % BatchSize == 0 || p == options.Photos)
                {
                    await FlushAsync(context, cancellationToken);
                }
            }

            items += options.Photos;
        }

        context.ChangeTracker.AutoDetectChangesEnabled = true;
        return new ScaleSeedResult(movies.Id, shows.Id, options.Movies, episodes, items, photosLibraryId);
    }

    private static string Pick(Random random) => Words[random.Next(Words.Length)];

    private static async Task<int> SaveAsync(MediaDbContext context, List<MediaItem> pending, CancellationToken cancellationToken)
    {
        context.MediaItems.AddRange(pending);
        var count = pending.Count;
        pending.Clear();
        await FlushAsync(context, cancellationToken);
        return count;
    }

    /// <summary>Kaydeder ve izleyiciyi boşaltır; bellek sabit kalır.</summary>
    private static async Task FlushAsync(MediaDbContext context, CancellationToken cancellationToken)
    {
        context.ChangeTracker.DetectChanges();
        await context.SaveChangesAsync(cancellationToken);
        context.ChangeTracker.Clear();
    }

    /// <summary>İzleyici boşaltıldıktan sonra tür, etiket ve kişiler yeniden izlenir (aynı kayıtlar tekrar eklenmesin).</summary>
    private static async Task<(List<Genre> Genres, List<Tag> Tags, List<Person> People)> NamesAsync(MediaDbContext context, CancellationToken cancellationToken) =>
        (await context.Genres.ToListAsync(cancellationToken), await context.Tags.ToListAsync(cancellationToken), await context.People.ToListAsync(cancellationToken));
}
