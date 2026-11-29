using MediaManager.Domain.Common;
using MediaManager.Domain.Operations;

namespace MediaManager.Domain.Tests.Operations;

public sealed class AuditEntryAndSettingTests
{
    private static readonly DateTime Now = new(2026, 11, 29, 12, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void Audit_entry_keeps_given_values()
    {
        var userId = Guid.CreateVersion7();

        var entry = AuditEntry.Create(AuditActor.User, "auth.login.failed", Now, userId, ipAddress: "192.168.1.20");

        Assert.Equal(7, entry.Id.Version);
        Assert.Equal("auth.login.failed", entry.Action);
        Assert.Equal(userId, entry.UserId);
        Assert.Equal("192.168.1.20", entry.IpAddress);
    }

    [Fact]
    public void User_actor_requires_user_id() =>
        Assert.Throws<DomainException>(() => AuditEntry.Create(AuditActor.User, "x", Now));

    [Fact]
    public void Cli_actor_does_not_require_user_id() =>
        Assert.Null(AuditEntry.Create(AuditActor.Cli, "user.password.reset", Now).UserId);

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Action_is_required(string action) =>
        Assert.Throws<DomainException>(() => AuditEntry.Create(AuditActor.System, action, Now));

    [Fact]
    public void Overlong_fields_are_rejected() =>
        Assert.Throws<DomainException>(() => AuditEntry.Create(
            AuditActor.System, "x", Now, targetId: new string('a', AuditEntry.MaxTargetIdLength + 1)));

    [Fact]
    public void Setting_update_increments_version()
    {
        var setting = new ServerSetting("Playback", "{}", Now, updatedByUserId: null);

        setting.Update("""{"maxTranscodes":2}""", Now.AddMinutes(1), updatedByUserId: null);

        Assert.Equal(1, setting.Version);
        Assert.Equal(Now.AddMinutes(1), setting.UpdatedAt);
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    public void Setting_key_is_required(string key) =>
        Assert.Throws<DomainException>(() => new ServerSetting(key, "{}", Now, updatedByUserId: null));
}
