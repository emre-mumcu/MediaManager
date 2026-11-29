using MediaManager.Domain.Common;
using MediaManager.Domain.Libraries;

namespace MediaManager.Domain.Tests.Libraries;

/// <summary>Risks.md S3: veritabanındaki göreli yol klasör dışına çıkamaz.</summary>
public sealed class ResolveFullPathTests
{
    private static readonly DateTime Now = new(2026, 11, 29, 12, 0, 0, DateTimeKind.Utc);

    private static LibraryFolder Folder(string path) => MediaLibrary.Create("x", LibraryKind.Movies, Now).AddFolder(path, Now);

    [Theory]
    [InlineData(@"D:\Filmler", @"Matrix (1999)\Matrix.mkv", @"D:\Filmler\Matrix (1999)\Matrix.mkv")]
    [InlineData(@"D:\", @"Filmler\a.mkv", @"D:\Filmler\a.mkv")]
    [InlineData(@"\\NAS\Filmler", @"a\b.mkv", @"\\NAS\Filmler\a\b.mkv")]
    [InlineData(@"D:\Filmler", "a/b.mkv", @"D:\Filmler\a\b.mkv")]
    public void Safe_relative_paths_resolve_under_the_folder(string folder, string relative, string expected) =>
        Assert.Equal(expected, Folder(folder).ResolveFullPath(relative));

    [Theory]
    [InlineData(@"..\Diziler\a.mkv")]
    [InlineData(@"a\..\..\Windows\win.ini")]
    [InlineData(@"C:\Windows\win.ini")]
    [InlineData(@"\\NAS\baska\a.mkv")]
    [InlineData(@"C:a.mkv")]
    [InlineData("")]
    public void Escaping_paths_are_rejected(string relative) =>
        Assert.Throws<DomainException>(() => Folder(@"D:\Filmler").ResolveFullPath(relative));
}
