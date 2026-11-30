using MediaManager.Domain.Accounts;

namespace MediaManager.Domain.Tests.Accounts;

/// <summary>Davet kuralları (Architecture §5.6): tek kullanımlık ve süreli.</summary>
public sealed class InvitationTests
{
    private static readonly DateTime Now = new(2026, 11, 30, 10, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void New_invitation_is_usable_until_it_expires()
    {
        var invitation = Create();

        Assert.Equal(Now + Invitation.DefaultLifetime, invitation.ExpiresAt);
        Assert.True(invitation.IsUsable(invitation.ExpiresAt - TimeSpan.FromSeconds(1)));
        Assert.False(invitation.IsUsable(invitation.ExpiresAt));
    }

    [Fact]
    public void Invitation_can_be_used_only_once()
    {
        var invitation = Create();
        var first = Guid.CreateVersion7();

        Assert.True(invitation.TryUse(first, Now.AddMinutes(1)));
        Assert.False(invitation.TryUse(Guid.CreateVersion7(), Now.AddMinutes(2)));

        Assert.Equal(first, invitation.UsedByUserId);
        Assert.Equal(Now.AddMinutes(1), invitation.UsedAt);
        Assert.False(invitation.IsUsable(Now.AddMinutes(3)));
    }

    [Fact]
    public void Expired_invitation_cannot_be_used()
    {
        var invitation = Create();

        Assert.False(invitation.TryUse(Guid.CreateVersion7(), invitation.ExpiresAt.AddSeconds(1)));
        Assert.Null(invitation.UsedAt);
    }

    [Fact]
    public void Library_list_has_no_duplicates()
    {
        var library = Guid.CreateVersion7();

        var invitation = Invitation.Create("hash", "User", Guid.CreateVersion7(), null, [library, library], 7, true, Now, Invitation.DefaultLifetime);

        Assert.Equal([library], invitation.LibraryIds);
        Assert.Equal((7, true), (invitation.MaxContentRatingAge, invitation.HideUnratedContent));
    }

    private static Invitation Create() =>
        Invitation.Create("hash", "User", Guid.CreateVersion7(), null, [], null, false, Now, Invitation.DefaultLifetime);
}
