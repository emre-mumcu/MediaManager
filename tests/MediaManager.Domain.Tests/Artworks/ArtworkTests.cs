using MediaManager.Domain.Artworks;
using MediaManager.Domain.Common;

namespace MediaManager.Domain.Tests.Artworks;

public sealed class ArtworkTests
{
    private static readonly DateTime Now = new(2026, 11, 29, 12, 0, 0, DateTimeKind.Utc);
    private static readonly Guid ItemId = Guid.CreateVersion7();

    [Fact]
    public void Video_frame_artwork_keeps_frame_time_and_starts_at_version_one()
    {
        var artwork = Artwork.Create(ItemId, ArtworkType.Poster, ArtworkSource.VideoFrame, @"artwork\ab\x\poster.webp", 600, 900, Now, TimeSpan.FromSeconds(60));

        Assert.Equal(1, artwork.Version);
        Assert.Equal(TimeSpan.FromSeconds(60).Ticks, artwork.FrameTimeTicks);
    }

    [Fact]
    public void Video_frame_artwork_requires_frame_time() =>
        Assert.Throws<DomainException>(() =>
            Artwork.Create(ItemId, ArtworkType.Poster, ArtworkSource.VideoFrame, "a.webp", 1, 1, Now));

    [Theory]
    [InlineData(@"C:\cache\a.webp")]
    [InlineData(@"\a.webp")]
    [InlineData(@"..\..\Data\mediamanager.db")]
    [InlineData(@"artwork\..\..\gizli.txt")]
    [InlineData("")]
    public void Cache_path_must_be_relative(string path) =>
        Assert.Throws<DomainException>(() =>
            Artwork.Create(ItemId, ArtworkType.Thumb, ArtworkSource.User, path, 1, 1, Now));

    [Fact]
    public void Replacing_increments_version()
    {
        var artwork = Artwork.Create(ItemId, ArtworkType.Backdrop, ArtworkSource.VideoFrame, "b.webp", 1920, 1080, Now, TimeSpan.FromSeconds(60));

        artwork.Replace(ArtworkSource.User, "b2.webp", 1920, 1080, Now.AddDays(1));

        Assert.Equal(2, artwork.Version);
        Assert.Equal(ArtworkSource.User, artwork.Source);
        Assert.Null(artwork.FrameTimeTicks);
    }
}
