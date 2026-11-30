using MediaManager.Domain.Common;
using MediaManager.Domain.Libraries;

namespace MediaManager.Domain.Tests.Libraries;

public sealed class MediaLibraryTests
{
    private static readonly DateTime Now = new(2026, 11, 29, 12, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void New_library_is_enabled_with_normalized_name()
    {
        var library = MediaLibrary.Create("  Aile Fotoğrafları ", LibraryKind.Photos, Now);

        Assert.Equal("Aile Fotoğrafları", library.Name);
        Assert.Equal("aile fotograflari", library.NormalizedName);
        Assert.True(library.IsEnabled);
        Assert.Equal(MediaLibrary.DefaultScanIntervalMinutes, library.ScanIntervalMinutes);
        Assert.Equal(7, library.Id.Version);
    }

    [Theory]
    [InlineData(0, true)]
    [InlineData(MediaLibrary.MinScanIntervalMinutes, true)]
    [InlineData(MediaLibrary.MaxScanIntervalMinutes, true)]
    [InlineData(MediaLibrary.MinScanIntervalMinutes - 1, false)]
    [InlineData(MediaLibrary.MaxScanIntervalMinutes + 1, false)]
    [InlineData(-60, false)]
    public void Scan_interval_is_off_or_within_limits(int minutes, bool valid)
    {
        var library = MediaLibrary.Create("Filmler", LibraryKind.Movies, Now);

        if (valid)
        {
            library.ConfigureScanning(minutes, watchForChanges: false, Now.AddHours(1));
            Assert.Equal((minutes, false, Now.AddHours(1)), (library.ScanIntervalMinutes, library.WatchForChanges, library.UpdatedAt));
        }
        else
        {
            var exception = Assert.Throws<DomainException>(() => library.ConfigureScanning(minutes, true, Now));
            Assert.Equal(DomainErrorCode.ScanIntervalInvalid, exception.Code);
            Assert.Equal(MediaLibrary.DefaultScanIntervalMinutes, library.ScanIntervalMinutes);
        }
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Name_is_required(string name) =>
        Assert.Throws<DomainException>(() => MediaLibrary.Create(name, LibraryKind.Movies, Now));

    [Fact]
    public void Overlong_name_is_rejected() =>
        Assert.Throws<DomainException>(() => MediaLibrary.Create(new string('a', MediaLibrary.MaxNameLength + 1), LibraryKind.Movies, Now));

    [Theory]
    [InlineData(@"D:\Filmler\", @"D:\Filmler")]
    [InlineData(@"D:/Filmler/Yeni", @"D:\Filmler\Yeni")]
    [InlineData(@"D:\Filmler\..\Diziler", @"D:\Diziler")]
    [InlineData(@"D:\", @"D:\")]
    [InlineData(@"\\NAS\Filmler\", @"\\NAS\Filmler")]
    public void Folder_paths_are_normalized(string input, string expected)
    {
        var library = MediaLibrary.Create("Filmler", LibraryKind.Movies, Now);

        var folder = library.AddFolder(input, Now);

        Assert.Equal(expected, folder.Path);
        Assert.Equal(library.Id, folder.LibraryId);
        Assert.Equal(SourceStatus.Unknown, folder.Status);
    }

    [Theory]
    [InlineData(@"\\NAS\Filmler", true)]
    [InlineData(@"D:\Filmler", false)]
    public void Network_paths_are_detected(string path, bool expected) =>
        Assert.Equal(expected, MediaLibrary.Create("x", LibraryKind.Movies, Now).AddFolder(path, Now).IsNetworkPath);

    [Theory]
    [InlineData("Filmler")]
    [InlineData(@"Filmler\Yeni")]
    [InlineData(@"D:Filmler")]
    [InlineData(@"\Filmler")]
    [InlineData("")]
    public void Relative_paths_are_rejected(string path) =>
        Assert.Throws<DomainException>(() => MediaLibrary.Create("x", LibraryKind.Movies, Now).AddFolder(path, Now));

    [Fact]
    public void Same_folder_with_different_case_is_rejected()
    {
        var library = MediaLibrary.Create("Filmler", LibraryKind.Movies, Now);
        library.AddFolder(@"D:\Filmler", Now);

        Assert.Throws<DomainException>(() => library.AddFolder(@"d:\FİLMLER\..\filmler\", Now));
    }

    [Theory]
    [InlineData(@"D:\Filmler", @"D:\Filmler\Yeni")]
    [InlineData(@"D:\Filmler\Yeni", @"D:\Filmler")]
    [InlineData(@"D:\", @"D:\Filmler")]
    public void Nested_folders_are_rejected_in_both_directions(string first, string second)
    {
        var library = MediaLibrary.Create("Filmler", LibraryKind.Movies, Now);
        library.AddFolder(first, Now);

        Assert.Throws<DomainException>(() => library.AddFolder(second, Now));
    }

    [Fact]
    public void Sibling_folders_with_common_prefix_are_allowed()
    {
        var library = MediaLibrary.Create("Filmler", LibraryKind.Movies, Now);
        library.AddFolder(@"D:\Film", Now);

        library.AddFolder(@"D:\Filmler", Now);
        library.AddFolder(@"E:\Film", Now);

        Assert.Equal(3, library.Folders.Count);
    }

    [Fact]
    public void Folders_can_be_removed_and_changes_increment_version()
    {
        var library = MediaLibrary.Create("Filmler", LibraryKind.Movies, Now);
        var folder = library.AddFolder(@"D:\Filmler", Now);

        library.RemoveFolder(folder.Id, Now.AddMinutes(1));

        Assert.Empty(library.Folders);
        Assert.Equal(2, library.Version);
        Assert.Equal(Now.AddMinutes(1), library.UpdatedAt);
        Assert.Throws<DomainException>(() => library.RemoveFolder(folder.Id, Now));
    }

    [Fact]
    public void Folder_status_tracks_last_online_time()
    {
        var folder = MediaLibrary.Create("x", LibraryKind.Movies, Now).AddFolder(@"E:\USB", Now);

        folder.UpdateStatus(SourceStatus.Online, Now);
        folder.UpdateStatus(SourceStatus.Offline, Now.AddHours(1), "Disk bağlı değil");

        Assert.Equal(SourceStatus.Offline, folder.Status);
        Assert.Equal(Now, folder.LastOnlineAt);
        Assert.Equal(Now.AddHours(1), folder.LastCheckedAt);
        Assert.Equal("Disk bağlı değil", folder.StatusMessage);
    }
}
