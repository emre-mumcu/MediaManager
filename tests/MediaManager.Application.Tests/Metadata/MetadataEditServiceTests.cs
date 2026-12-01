using MediaManager.Application.Metadata;
using MediaManager.Application.Security;
using MediaManager.Application.Users;
using MediaManager.Domain.Accounts;
using MediaManager.Domain.Libraries;
using MediaManager.Domain.Media;
using MediaManager.Domain.Metadata;
using MediaManager.Testing;
using Microsoft.EntityFrameworkCore;

namespace MediaManager.Application.Tests.Metadata;

/// <summary>Elle düzenleme, otomatik kilit, kilidi kaldırınca kaynağa dönüş, toplu düzenleme ve yetki (İB 6.5b).</summary>
public sealed class MetadataEditServiceTests
{
    private const string Folder = @"D:\Filmler";
    private static readonly DateTime Now = new(2026, 12, 1, 12, 0, 0, DateTimeKind.Utc);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Changed_fields_are_saved_and_locked_automatically()
    {
        using var database = await TestDatabase.CreateAsync();
        var seed = await SeedAsync(database);
        await using var context = database.CreateContext();
        var service = Service(context, new FakeMediaFileSystem());
        var state = (await service.GetAsync(seed.Film, Ct))!;

        var result = await service.SaveAsync(seed.Film, state.Version, state.Values with
        {
            Title = "Yeni Başlık",
            Genres = ["Dram", "Komedi"],
            Actors = [new ActorLine("Oyuncu Bir", "Rol"), new ActorLine("Oyuncu İki", null)],
            Directors = ["Yönetmen"],
            Countries = ["Türkiye", "DE"],
            OriginalLanguage = "Türkçe",
            PersonalRating = 8,
        }, Ct);

        Assert.True(result.Succeeded);
        var saved = (await Service(database.CreateContext(), new FakeMediaFileSystem()).GetAsync(seed.Film, Ct))!.Values;
        Assert.Equal(("Yeni Başlık", 8, "tur"), (saved.Title, saved.PersonalRating, saved.OriginalLanguage));
        Assert.Equal(["Dram", "Komedi"], saved.Genres);
        Assert.Equal(["DE", "TR"], saved.Countries.Order(StringComparer.Ordinal));
        Assert.Equal([new ActorLine("Oyuncu Bir", "Rol"), new ActorLine("Oyuncu İki", null)], saved.Actors);
        Assert.Equal(["Yönetmen"], saved.Directors);
        Assert.Equal(
            MetadataField.Title | MetadataField.Genres | MetadataField.People | MetadataField.Countries | MetadataField.Language | MetadataField.PersonalRating,
            saved.Locks);
    }

    [Fact]
    public async Task Edited_fields_survive_the_next_scan_and_unlocking_reverts_to_the_local_source()
    {
        using var database = await TestDatabase.CreateAsync();
        var seed = await SeedAsync(database);
        var fileSystem = new FakeMediaFileSystem().AddFile(Folder, "Film (2010).mkv").AddFile(Folder, "Film (2010).nfo", content: "<movie><plot>NFO konusu.</plot></movie>");
        await using (var context = database.CreateContext())
        {
            var service = Service(context, fileSystem);
            var state = (await service.GetAsync(seed.Film, Ct))!;
            Assert.True((await service.SaveAsync(seed.Film, state.Version, state.Values with { Title = "Elle Başlık", Overview = "Elle konu." }, Ct)).Succeeded);
        }

        await using (var context = database.CreateContext())
        {
            await TestServices.Metadata(context, fileSystem, Now).RefreshAsync([seed.Film], Ct);
        }

        await using (var context = database.CreateContext())
        {
            var item = await context.MediaItems.SingleAsync(i => i.Id == seed.Film, Ct);
            Assert.Equal(("Elle Başlık", "Elle konu."), (item.Title, item.Overview));

            // Kilitler kaldırılır, değerler aynı kalır: alanlar NFO'ya ve dosya adına döner.
            var service = Service(context, fileSystem);
            var state = (await service.GetAsync(seed.Film, Ct))!;
            Assert.True((await service.SaveAsync(seed.Film, state.Version, state.Values with { Locks = MetadataField.None }, Ct)).Succeeded);
        }

        await using var check = database.CreateContext();
        var reverted = await check.MediaItems.SingleAsync(i => i.Id == seed.Film, Ct);
        Assert.Equal(("Film", "NFO konusu.", MetadataField.None), (reverted.Title, reverted.Overview, reverted.LockedFields));
    }

    [Fact]
    public async Task Stale_form_invalid_values_and_unknown_codes_are_rejected()
    {
        using var database = await TestDatabase.CreateAsync();
        var seed = await SeedAsync(database);
        await using var context = database.CreateContext();
        var service = Service(context, new FakeMediaFileSystem());
        var state = (await service.GetAsync(seed.Film, Ct))!;

        Assert.Equal(MetadataEditError.Conflict, (await service.SaveAsync(seed.Film, state.Version - 1, state.Values, Ct)).Error);
        var invalid = await service.SaveAsync(seed.Film, state.Version, state.Values with { Year = 1500 }, Ct);
        Assert.Equal((MetadataEditError.Invalid, "Year"), (invalid.Error, invalid.Detail));
        Assert.Equal(MetadataEditError.Invalid, (await service.SaveAsync(seed.Film, state.Version, state.Values with { Title = "  " }, Ct)).Error);
        var country = await service.SaveAsync(seed.Film, state.Version, state.Values with { Countries = ["Atlantis"] }, Ct);
        Assert.Equal((MetadataEditError.UnknownCountry, "Atlantis"), (country.Error, country.Detail));
        Assert.Equal(MetadataEditError.UnknownLanguage, (await service.SaveAsync(seed.Film, state.Version, state.Values with { OriginalLanguage = "Klingonca" }, Ct)).Error);
        Assert.Equal(MetadataEditError.NotFound, (await service.SaveAsync(Guid.CreateVersion7(), 0, state.Values, Ct)).Error);
    }

    [Fact]
    public async Task Locks_not_on_the_form_are_kept()
    {
        using var database = await TestDatabase.CreateAsync();
        var seed = await SeedAsync(database);
        await using var context = database.CreateContext();
        var item = await context.MediaItems.SingleAsync(i => i.Id == seed.Film, Ct);
        item.SetLockedFields(MetadataField.Collections | MetadataField.Artwork, Now);
        await context.SaveChangesAsync(Ct);
        var service = Service(context, new FakeMediaFileSystem());
        var state = (await service.GetAsync(seed.Film, Ct))!;

        await service.SaveAsync(seed.Film, state.Version, state.Values with { Locks = MetadataField.None }, Ct);

        Assert.Equal(MetadataField.Collections | MetadataField.Artwork, (await context.MediaItems.SingleAsync(i => i.Id == seed.Film, Ct)).LockedFields);
    }

    [Theory]
    [InlineData(AppRoles.User, false, false)]
    [InlineData(AppRoles.Child, false, false)]
    [InlineData(AppRoles.FamilyAdmin, true, true)]
    [InlineData(AppRoles.FamilyAdmin, false, false)]
    public async Task Only_editors_with_library_access_can_edit(string role, bool granted, bool allowed)
    {
        using var database = await TestDatabase.CreateAsync();
        var seed = await SeedAsync(database);
        var userId = await database.CreateUserAsync();
        if (granted)
        {
            await using var grant = database.CreateContext();
            grant.UserLibraryAccess.Add(new UserLibraryAccess(userId, seed.Library, Now));
            await grant.SaveChangesAsync(Ct);
        }

        await using var context = database.CreateContext();
        var service = new MetadataEditService(context, TestAccess.For(context, userId, new AccessProfile([role], null, false)),
            TestServices.Metadata(context, new FakeMediaFileSystem(), Now), new FixedTimeProvider(Now));
        var admin = (await Service(context, new FakeMediaFileSystem()).GetAsync(seed.Film, Ct))!;

        Assert.Equal(allowed, await service.GetAsync(seed.Film, Ct) is not null);
        var result = await service.SaveAsync(seed.Film, admin.Version, admin.Values with { Title = "Değişti" }, Ct);
        Assert.Equal(allowed, result.Succeeded);
        Assert.Equal(allowed, await service.BulkAsync([seed.Film], BulkMetadataAction.AddTag, "Etiket", Ct) is { Succeeded: true, Affected: 1 });
    }

    [Fact]
    public async Task Bulk_edit_adds_and_removes_genres_tags_and_collections_and_locks_them()
    {
        using var database = await TestDatabase.CreateAsync();
        var seed = await SeedAsync(database);
        await using var context = database.CreateContext();
        var service = Service(context, new FakeMediaFileSystem());
        Guid[] both = [seed.Film, seed.Other];

        Assert.Equal(2, (await service.BulkAsync(both, BulkMetadataAction.AddGenre, "Dram", Ct)).Affected);
        Assert.Equal(0, (await service.BulkAsync(both, BulkMetadataAction.AddGenre, "DRAM", Ct)).Affected);
        Assert.Equal(1, (await service.BulkAsync([seed.Film], BulkMetadataAction.RemoveGenre, "dram", Ct)).Affected);
        Assert.Equal(2, (await service.BulkAsync(both, BulkMetadataAction.AddTag, "Hafta sonu", Ct)).Affected);
        Assert.Equal(2, (await service.BulkAsync(both, BulkMetadataAction.AddToCollection, "Seri", Ct)).Affected);
        Assert.Equal(1, (await service.BulkAsync([seed.Other], BulkMetadataAction.RemoveFromCollection, "seri", Ct)).Affected);
        Assert.Equal(MetadataEditError.NameRequired, (await service.BulkAsync(both, BulkMetadataAction.AddTag, " ", Ct)).Error);

        await using var check = database.CreateContext();
        var film = await check.MediaItems.Include(i => i.Genres).Include(i => i.Tags).SingleAsync(i => i.Id == seed.Film, Ct);
        var other = await check.MediaItems.Include(i => i.Genres).SingleAsync(i => i.Id == seed.Other, Ct);
        Assert.Empty(film.Genres);
        Assert.Equal("Dram", other.Genres.Single().Name);
        Assert.Equal("Hafta sonu", film.Tags.Single().Name);
        Assert.Equal([seed.Film], await check.CollectionItems.Select(c => c.MediaItemId).ToListAsync(Ct));
        Assert.Equal(MetadataField.Genres | MetadataField.Tags | MetadataField.Collections, film.LockedFields);
    }

    [Fact]
    public async Task Age_rating_is_edited_one_by_one_or_in_bulk_and_locked()
    {
        using var database = await TestDatabase.CreateAsync();
        var seed = await SeedAsync(database);
        await using var context = database.CreateContext();
        var service = Service(context, new FakeMediaFileSystem());
        var ratings = await service.ListRatingsAsync(Ct);
        Assert.Equal(["0+", "7+", "13+", "16+", "18+"], ratings.Select(r => r.Code));
        var thirteen = ratings.Single(r => r.Code == "13+").Id;

        var state = (await service.GetAsync(seed.Film, Ct))!;
        Assert.True((await service.SaveAsync(seed.Film, state.Version, state.Values with { ContentRatingId = thirteen }, Ct)).Succeeded);
        var saved = (await service.GetAsync(seed.Film, Ct))!;
        Assert.Equal((thirteen, MetadataField.ContentRating), (saved.Values.ContentRatingId, saved.Values.Locks));
        var unknown = await service.SaveAsync(seed.Film, saved.Version, saved.Values with { ContentRatingId = Guid.NewGuid() }, Ct);
        Assert.Equal((MetadataEditError.Invalid, nameof(MetadataField.ContentRating)), (unknown.Error, unknown.Detail));

        Guid[] both = [seed.Film, seed.Other];
        Assert.Equal(1, (await service.BulkAsync(both, BulkMetadataAction.SetContentRating, " 13+ ", Ct)).Affected);
        Assert.Equal(MetadataEditError.Invalid, (await service.BulkAsync(both, BulkMetadataAction.SetContentRating, "PG-13", Ct)).Error);
        Assert.Equal(2, (await service.BulkAsync(both, BulkMetadataAction.ClearContentRating, string.Empty, Ct)).Affected);

        await using var check = database.CreateContext();
        Assert.All(await check.MediaItems.Where(i => both.Contains(i.Id)).ToListAsync(Ct),
            item => Assert.Equal((null, MetadataField.ContentRating), (item.ContentRatingId, item.LockedFields)));
    }

    private static MetadataEditService Service(Infrastructure.Persistence.MediaDbContext context, FakeMediaFileSystem fileSystem) =>
        new(context, TestAccess.Administrator(context), TestServices.Metadata(context, fileSystem, Now), new FixedTimeProvider(Now));

    private static async Task<Seed> SeedAsync(TestDatabase database)
    {
        var library = MediaLibrary.Create("Filmler", LibraryKind.Movies, Now);
        var folder = library.AddFolder(Folder, Now);
        folder.UpdateStatus(SourceStatus.Online, Now);
        var film = new Movie(library.Id, "Film", 2010, Now);
        film.AddFile(folder.Id, "Film (2010).mkv", 1000, new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc));
        var other = new Movie(library.Id, "Diğer", 2011, Now);
        other.AddFile(folder.Id, "Diğer (2011).mkv", 1000, Now);
        await using var context = database.CreateContext();
        context.MediaLibraries.Add(library);
        context.MediaItems.AddRange(film, other);
        await context.SaveChangesAsync(Ct);
        return new Seed(library.Id, film.Id, other.Id);
    }

    private sealed record Seed(Guid Library, Guid Film, Guid Other);
}
