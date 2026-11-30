using MediaManager.Application.Accounts;
using MediaManager.Domain.Operations;
using MediaManager.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace MediaManager.Application.Tests.Accounts;

/// <summary>Sunucu tarafı oturumlar ve cihazlar (İB 5.3b, ADR-0014).</summary>
public sealed class SessionServiceTests
{
    private const string EdgeOnWindows =
        "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/140.0.0.0 Safari/537.36 Edg/140.0.0.0";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Start_creates_a_named_device_and_reuses_it_only_for_the_same_user()
    {
        using var database = await TestDatabase.CreateAsync();
        var alice = await database.CreateUserAsync();
        var bob = await database.CreateUserAsync();
        var clock = new FixedTimeProvider(DateTimeOffset.UtcNow);
        using var cache = new MemoryCache(new MemoryCacheOptions());

        var (_, device) = await StartAsync(database, cache, clock, alice, new ClientInfo("192.168.1.5", EdgeOnWindows, null));
        var (_, sameDevice) = await StartAsync(database, cache, clock, alice, new ClientInfo("192.168.1.5", EdgeOnWindows, device));
        var (_, bobsDevice) = await StartAsync(database, cache, clock, bob, new ClientInfo("192.168.1.5", EdgeOnWindows, device));

        Assert.Equal(device, sameDevice);
        Assert.NotEqual(device, bobsDevice); // başka kullanıcının cihaz çerezi devralınmaz
        await using var context = database.CreateContext();
        Assert.Equal("Edge · Windows", (await context.UserDevices.SingleAsync(d => d.Id == device, Ct)).Name);
        Assert.Equal(3, await context.UserSessions.CountAsync(Ct));
    }

    [Fact]
    public async Task Sign_in_from_a_new_device_notifies_the_user_but_the_first_sign_in_does_not()
    {
        using var database = await TestDatabase.CreateAsync();
        var alice = await database.CreateUserAsync();
        var clock = new FixedTimeProvider(DateTimeOffset.UtcNow);
        using var cache = new MemoryCache(new MemoryCacheOptions());

        var (_, laptop) = await StartAsync(database, cache, clock, alice, new ClientInfo("192.168.1.5", EdgeOnWindows, null));
        await StartAsync(database, cache, clock, alice, new ClientInfo("192.168.1.5", EdgeOnWindows, laptop)); // aynı cihaz
        await using (var context = database.CreateContext())
        {
            Assert.Equal(0, await context.Notifications.CountAsync(Ct));
        }

        await StartAsync(database, cache, clock, alice, new ClientInfo("192.168.1.9", "Mozilla/5.0 (X11; Linux x86_64; rv:140.0) Gecko/20100101 Firefox/140.0", null));

        await using var check = database.CreateContext();
        var notification = await check.Notifications.SingleAsync(Ct);
        Assert.Equal((alice, NotificationType.NewDeviceSignIn, SessionService.NewDeviceMessageKey), (notification.UserId, notification.Type, notification.MessageKey));
        Assert.Equal("[\"Firefox \\u00B7 Linux\",\"192.168.1.9\"]", notification.ArgsJson);
        Assert.Null(notification.ReadAt);
    }

    [Fact]
    public async Task Devices_first_seen_recently_are_marked_new_in_the_session_list()
    {
        using var database = await TestDatabase.CreateAsync();
        var alice = await database.CreateUserAsync();
        var clock = new FixedTimeProvider(DateTimeOffset.UtcNow);
        using var cache = new MemoryCache(new MemoryCacheOptions());
        var (old, oldDevice) = await StartAsync(database, cache, clock, alice, new ClientInfo(null, EdgeOnWindows, null));

        clock.Now = clock.Now + SessionService.NewDeviceWindow + TimeSpan.FromDays(1);
        var (current, _) = await StartAsync(database, cache, clock, alice, new ClientInfo(null, EdgeOnWindows, oldDevice));
        var (fresh, _) = await StartAsync(database, cache, clock, alice, new ClientInfo(null, EdgeOnWindows, null));

        await using var context = database.CreateContext();
        var list = await new SessionService(context, cache, clock).ListAsync(alice, current, Ct);
        Assert.False(list.Single(s => s.Id == current).IsNewDevice);
        Assert.True(list.Single(s => s.Id == fresh).IsNewDevice);
        Assert.DoesNotContain(list, s => s.Id == old); // 30 günlük oturum süresi doldu
    }

    [Fact]
    public async Task Validation_is_cached_and_revocation_takes_effect_immediately_in_process()
    {
        using var database = await TestDatabase.CreateAsync();
        var alice = await database.CreateUserAsync();
        var clock = new FixedTimeProvider(DateTimeOffset.UtcNow);
        using var cache = new MemoryCache(new MemoryCacheOptions());
        var (session, _) = await StartAsync(database, cache, clock, alice, new ClientInfo(null, null, null));

        Assert.True(await ValidateAsync(database, cache, clock, session, alice));

        await using (var context = database.CreateContext())
        {
            Assert.True(await new SessionService(context, cache, clock).RevokeAsync(alice, session, null, Ct));
        }

        Assert.False(await ValidateAsync(database, cache, clock, session, alice));
    }

    [Fact]
    public async Task Session_of_another_user_is_not_valid()
    {
        using var database = await TestDatabase.CreateAsync();
        var alice = await database.CreateUserAsync();
        var clock = new FixedTimeProvider(DateTimeOffset.UtcNow);
        using var cache = new MemoryCache(new MemoryCacheOptions());
        var (session, _) = await StartAsync(database, cache, clock, alice, new ClientInfo(null, null, null));

        Assert.False(await ValidateAsync(database, cache, clock, session, Guid.CreateVersion7()));
    }

    [Fact]
    public async Task Users_cannot_revoke_each_others_sessions()
    {
        using var database = await TestDatabase.CreateAsync();
        var alice = await database.CreateUserAsync();
        var bob = await database.CreateUserAsync();
        var clock = new FixedTimeProvider(DateTimeOffset.UtcNow);
        using var cache = new MemoryCache(new MemoryCacheOptions());
        var (bobsSession, _) = await StartAsync(database, cache, clock, bob, new ClientInfo(null, null, null));

        await using var context = database.CreateContext();
        Assert.False(await new SessionService(context, cache, clock).RevokeAsync(alice, bobsSession, null, Ct));
        Assert.True(await ValidateAsync(database, cache, clock, bobsSession, bob));
    }

    [Fact]
    public async Task Revoking_others_keeps_the_current_session_and_lists_only_active_ones()
    {
        using var database = await TestDatabase.CreateAsync();
        var alice = await database.CreateUserAsync();
        var clock = new FixedTimeProvider(DateTimeOffset.UtcNow);
        using var cache = new MemoryCache(new MemoryCacheOptions());
        var (current, _) = await StartAsync(database, cache, clock, alice, new ClientInfo(null, null, null));
        await StartAsync(database, cache, clock, alice, new ClientInfo(null, null, null));
        await StartAsync(database, cache, clock, alice, new ClientInfo(null, null, null));

        await using var context = database.CreateContext();
        var service = new SessionService(context, cache, clock);
        Assert.Equal(3, (await service.ListAsync(alice, current, Ct)).Count);
        Assert.Equal(2, await service.RevokeOthersAsync(alice, current, null, Ct));

        var remaining = Assert.Single(await service.ListAsync(alice, current, Ct));
        Assert.True(remaining.IsCurrent);
        Assert.True(await ValidateAsync(database, cache, clock, current, alice));
    }

    [Fact]
    public async Task Idle_sessions_expire()
    {
        using var database = await TestDatabase.CreateAsync();
        var alice = await database.CreateUserAsync();
        var clock = new FixedTimeProvider(DateTimeOffset.UtcNow);
        using var cache = new MemoryCache(new MemoryCacheOptions());
        var (session, _) = await StartAsync(database, cache, clock, alice, new ClientInfo(null, null, null));

        clock.Now = clock.Now.AddDays(31);
        using var freshCache = new MemoryCache(new MemoryCacheOptions());

        Assert.False(await ValidateAsync(database, freshCache, clock, session, alice));
    }

    private static async Task<(Guid Session, Guid Device)> StartAsync(
        TestDatabase database, IMemoryCache cache, TimeProvider clock, Guid userId, ClientInfo client)
    {
        await using var context = database.CreateContext();
        return await new SessionService(context, cache, clock).StartAsync(userId, client, Ct);
    }

    private static async Task<bool> ValidateAsync(TestDatabase database, IMemoryCache cache, TimeProvider clock, Guid session, Guid userId)
    {
        await using var context = database.CreateContext();
        return await new SessionService(context, cache, clock).IsValidAsync(session, userId, null, Ct);
    }
}
