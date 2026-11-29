using MediaManager.Domain.Operations;
using MediaManager.Infrastructure.Persistence;
using MediaManager.Testing;
using Microsoft.EntityFrameworkCore;

namespace MediaManager.Infrastructure.Tests.Persistence;

public sealed class MediaDbContextTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Model_has_no_DateTimeOffset_properties()
    {
        // ADR-0010: SQLite'ta DateTimeOffset sıralanamaz ve karşılaştırılamaz. Identity'nin değiştirilemeyen LockoutEnd
        // özelliği gibi istisnalar ancak UTC DateTime olarak saklanıyorsa kabul edilir.
        using var database = await TestDatabase.CreateAsync(migrate: false);
        await using var context = database.CreateContext();

        var offenders = context.Model.GetEntityTypes()
            .SelectMany(entity => entity.GetProperties())
            .Where(property => Nullable.GetUnderlyingType(property.ClrType) == typeof(DateTimeOffset)
                || property.ClrType == typeof(DateTimeOffset))
            .Where(property => property.GetValueConverter()?.ProviderClrType != typeof(DateTime))
            .Select(property => $"{property.DeclaringType.Name}.{property.Name}")
            .ToList();

        Assert.Empty(offenders);
    }

    [Fact]
    public async Task Model_matches_the_latest_migration()
    {
        using var database = await TestDatabase.CreateAsync(migrate: false);
        await using var context = database.CreateContext();

        Assert.False(context.Database.HasPendingModelChanges(), "Model değişti ama migration eklenmedi (dotnet ef migrations add).");
    }

    [Fact]
    public async Task Dates_are_read_back_as_utc()
    {
        using var database = await TestDatabase.CreateAsync();
        var created = new DateTime(2026, 11, 29, 10, 30, 0, DateTimeKind.Utc);
        var job = BackgroundJob.Create(JobKind.LibraryScan, JobPriority.Normal, created);

        await using (var context = database.CreateContext())
        {
            context.BackgroundJobs.Add(job);
            await context.SaveChangesAsync(Ct);
        }

        await using (var context = database.CreateContext())
        {
            var loaded = await context.BackgroundJobs.SingleAsync(j => j.Id == job.Id, Ct);
            Assert.Equal(DateTimeKind.Utc, loaded.CreatedAt.Kind);
            Assert.Equal(created, loaded.CreatedAt);
            Assert.Equal(7, loaded.Id.Version);
        }
    }

    [Fact]
    public async Task Concurrent_setting_updates_are_detected()
    {
        using var database = await TestDatabase.CreateAsync();
        var now = new DateTime(2026, 11, 29, 0, 0, 0, DateTimeKind.Utc);

        await using (var context = database.CreateContext())
        {
            context.ServerSettings.Add(new ServerSetting("Playback", "{}", now, updatedByUserId: null));
            await context.SaveChangesAsync(Ct);
        }

        await using var first = database.CreateContext();
        await using var second = database.CreateContext();
        var firstCopy = await first.ServerSettings.SingleAsync(Ct);
        var secondCopy = await second.ServerSettings.SingleAsync(Ct);

        firstCopy.Update("""{"a":1}""", now, updatedByUserId: null);
        await first.SaveChangesAsync(Ct);

        secondCopy.Update("""{"a":2}""", now, updatedByUserId: null);
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => second.SaveChangesAsync(Ct));
    }

    [Theory]
    [InlineData(DateTimeKind.Utc, 10)]
    [InlineData(DateTimeKind.Unspecified, 10)]
    public void Converter_keeps_utc_and_treats_unspecified_as_utc(DateTimeKind kind, int expectedHour)
    {
        var converted = UtcDateTimeConverter.ToUtc(new DateTime(2026, 1, 1, 10, 0, 0, kind));

        Assert.Equal(DateTimeKind.Utc, converted.Kind);
        Assert.Equal(expectedHour, converted.Hour);
    }

    [Fact]
    public void Converter_converts_local_time_to_utc()
    {
        var local = new DateTime(2026, 1, 1, 10, 0, 0, DateTimeKind.Local);

        Assert.Equal(local.ToUniversalTime(), UtcDateTimeConverter.ToUtc(local));
    }
}
