using MediaManager.Application.Abstractions;
using MediaManager.Application.Audit;
using MediaManager.Domain.Operations;
using MediaManager.Testing;

namespace MediaManager.Application.Tests.Audit;

/// <summary>Audit görüntüleyici (İB 10.3): kategori, kullanıcı ve yerel gün filtresi; en yeni önce sayfalama.</summary>
public sealed class AuditQueriesTests
{
    private static readonly DateTime Day = new(2026, 12, 6, 0, 0, 0, DateTimeKind.Utc);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Filters_by_category_user_and_day_and_pages_newest_first()
    {
        using var database = await TestDatabase.CreateAsync();
        var alice = await database.CreateUserAsync();

        await using (var context = database.CreateContext())
        {
            for (var i = 0; i < AuditQueries.PageSize + 5; i++)
            {
                context.AuditLog.Add(AuditEntry.Create(AuditActor.User, AuditActions.LoginSucceeded, Day.AddMinutes(i), alice));
            }

            context.AuditLog.Add(AuditEntry.Create(AuditActor.System, AuditActions.LibraryDeleted, Day.AddDays(-1), targetType: "Library", targetId: "x"));
            context.AuditLog.Add(AuditEntry.Create(AuditActor.Cli, AuditActions.LibraryFolderRemoved, Day.AddDays(1)));
            await context.SaveChangesAsync(Ct);
        }

        await using var check = database.CreateContext();
        var queries = new AuditQueries(check, new FixedUserAccounts(User(alice, "ayşe"), User(Guid.NewGuid(), "Ali")), new UtcTimeProvider());

        var first = await queries.ListAsync(new AuditFilter(null, null, null, null, 1), Ct);
        Assert.Equal((AuditQueries.PageSize + 7, 2), (first.Total, first.PageCount));
        Assert.Equal(AuditActions.LibraryFolderRemoved, first.Rows[0].Action);
        Assert.Equal("ayşe", first.Rows[1].UserName);
        Assert.Equal(["Ali", "ayşe"], first.Users.Select(u => u.Name));

        var library = await queries.ListAsync(new AuditFilter("library", null, null, null, 1), Ct);
        Assert.Equal(2, library.Total);
        Assert.Null(library.Rows.Single(r => r.TargetId == "x").UserName);

        var day = await queries.ListAsync(new AuditFilter(null, alice, DateOnly.FromDateTime(Day), DateOnly.FromDateTime(Day), 9), Ct);
        Assert.Equal((AuditQueries.PageSize + 5, 2), (day.Total, day.Page));
        Assert.Equal(5, day.Rows.Count);

        // Bilinmeyen kategori yok sayılır.
        Assert.Equal(first.Total, (await queries.ListAsync(new AuditFilter("x", null, null, null, 1), Ct)).Total);
    }

    private static UserAccountInfo User(Guid id, string name) =>
        new(id, name, name, "User", true, null, null, false, Day, null);

    private sealed class UtcTimeProvider : TimeProvider
    {
        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
    }
}
