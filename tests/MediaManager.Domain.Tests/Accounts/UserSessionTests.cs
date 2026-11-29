using MediaManager.Domain.Accounts;

namespace MediaManager.Domain.Tests.Accounts;

/// <summary>Sunucu tarafı oturum kuralları (ADR-0014).</summary>
public sealed class UserSessionTests
{
    private static readonly DateTime Start = new(2026, 11, 30, 10, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void New_session_is_active_until_the_idle_lifetime_ends()
    {
        var session = new UserSession(Guid.CreateVersion7(), null, "192.168.1.5", Start);

        Assert.True(session.IsActive(Start + UserSession.IdleLifetime - TimeSpan.FromSeconds(1)));
        Assert.False(session.IsActive(Start + UserSession.IdleLifetime));
    }

    [Fact]
    public void Activity_is_recorded_at_most_every_five_minutes_and_extends_the_lifetime()
    {
        var session = new UserSession(Guid.CreateVersion7(), null, "192.168.1.5", Start);

        Assert.False(session.Touch(Start.AddMinutes(4), "192.168.1.6"));
        Assert.Equal("192.168.1.5", session.IpAddress);

        Assert.True(session.Touch(Start.AddMinutes(6), "192.168.1.6"));
        Assert.Equal(Start.AddMinutes(6), session.LastSeenAt);
        Assert.Equal(Start.AddMinutes(6) + UserSession.IdleLifetime, session.ExpiresAt);
        Assert.Equal("192.168.1.6", session.IpAddress);
    }

    [Fact]
    public void Revoked_session_stays_revoked_and_keeps_the_first_revocation_time()
    {
        var session = new UserSession(Guid.CreateVersion7(), null, null, Start);

        session.Revoke(Start.AddMinutes(1));
        session.Revoke(Start.AddMinutes(2));

        Assert.Equal(Start.AddMinutes(1), session.RevokedAt);
        Assert.False(session.IsActive(Start.AddMinutes(3)));
        Assert.False(session.Touch(Start.AddHours(1), null));
    }

    [Fact]
    public void Long_values_are_truncated_to_column_limits()
    {
        var session = new UserSession(Guid.CreateVersion7(), null, new string('1', 80), Start);
        var device = new UserDevice(Guid.CreateVersion7(), new string('x', 150), Start);

        Assert.Equal(UserSession.MaxIpAddressLength, session.IpAddress!.Length);
        Assert.Equal(UserDevice.MaxNameLength, device.Name.Length);
        Assert.Equal("?", new UserDevice(Guid.CreateVersion7(), "  ", Start).Name);
    }
}
