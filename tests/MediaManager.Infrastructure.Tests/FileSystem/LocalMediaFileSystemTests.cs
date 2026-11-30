using System.Diagnostics;
using MediaManager.Infrastructure.FileSystem;
using MediaManager.Testing;

namespace MediaManager.Infrastructure.Tests.FileSystem;

public sealed class LocalMediaFileSystemTests : IDisposable
{
    private readonly TemporaryDirectory _root = new("mm-fs-");
    private readonly TemporaryDirectory _outside = new("mm-fs-outside-");
    private readonly LocalMediaFileSystem _fileSystem = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public void Lists_nested_files_with_relative_paths_size_and_utc_time()
    {
        Write(@"Şaban Oğlu Şaban (1977)\Şaban Oğlu Şaban (1977).mkv", 1234);
        Write("kök.mp4", 10);

        var entries = _fileSystem.EnumerateFiles(_root.Path, Ct).OrderBy(e => e.RelativePath, StringComparer.Ordinal).ToList();

        Assert.Equal(["kök.mp4", @"Şaban Oğlu Şaban (1977)\Şaban Oğlu Şaban (1977).mkv"], entries.Select(e => e.RelativePath));
        Assert.Equal(1234, entries[1].SizeBytes);
        Assert.Equal(DateTimeKind.Utc, entries[1].ModifiedAtUtc.Kind);
    }

    [Fact]
    public void Hidden_files_and_folders_are_skipped()
    {
        Write("görünür.mkv");
        var hiddenFile = Write("gizli.mkv");
        File.SetAttributes(hiddenFile, FileAttributes.Hidden);
        var hiddenFolder = Directory.CreateDirectory(_root.Combine(".gizli-klasör"));
        hiddenFolder.Attributes |= FileAttributes.Hidden;
        File.WriteAllText(Path.Combine(hiddenFolder.FullName, "içerik.mkv"), "x");

        var entries = _fileSystem.EnumerateFiles(_root.Path, Ct).Select(e => e.RelativePath).ToList();

        Assert.Equal(["görünür.mkv"], entries);
    }

    [Fact]
    public void Junctions_pointing_outside_the_folder_are_not_followed()
    {
        // Risks.md S3: medya klasörüne konmuş bir junction klasör dışındaki dosyaları açığa çıkarmamalı.
        File.WriteAllText(Path.Combine(_outside.Path, "dışarıdaki.mkv"), "x");
        Write("içerideki.mkv");
        CreateJunction(_root.Combine("bağlantı"), _outside.Path);
        Assert.True(File.Exists(_root.Combine("bağlantı", "dışarıdaki.mkv")), "Junction oluşturulamadı.");

        var entries = _fileSystem.EnumerateFiles(_root.Path, Ct).Select(e => e.RelativePath).ToList();

        Assert.Equal(["içerideki.mkv"], entries);
    }

    [Fact]
    public void Missing_directory_is_reported()
    {
        Assert.True(_fileSystem.DirectoryExists(_root.Path));
        Assert.False(_fileSystem.DirectoryExists(_root.Combine("yok")));
    }

    [Fact]
    public void Probe_reports_online_offline_and_access_denied()
    {
        var locked = Directory.CreateDirectory(_root.Combine("kilitli"));
        Write(@"kilitli\film.mkv");
        var rule = new System.Security.AccessControl.FileSystemAccessRule(
            System.Security.Principal.WindowsIdentity.GetCurrent().User!,
            System.Security.AccessControl.FileSystemRights.ListDirectory,
            System.Security.AccessControl.AccessControlType.Deny);
        var security = locked.GetAccessControl();
        security.AddAccessRule(rule);
        locked.SetAccessControl(security);

        try
        {
            Assert.Equal(Domain.Libraries.SourceStatus.Online, _fileSystem.ProbeFolder(_root.Path));
            Assert.Equal(Domain.Libraries.SourceStatus.Offline, _fileSystem.ProbeFolder(_root.Combine("yok")));
            Assert.Equal(Domain.Libraries.SourceStatus.Offline, _fileSystem.ProbeFolder(@"Q:\Takılı Olmayan Disk"));
            Assert.Equal(Domain.Libraries.SourceStatus.AccessDenied, _fileSystem.ProbeFolder(locked.FullName));
        }
        finally
        {
            security.RemoveAccessRule(rule);
            locked.SetAccessControl(security);
        }
    }

    [Theory]
    [InlineData(@"C:\Filmler")]
    [InlineData(@"\\NAS\Filmler")]
    [InlineData(@"Filmler")]
    public void Local_and_unc_paths_are_not_mapped_drives(string path) => Assert.False(_fileSystem.IsMappedNetworkDrive(path));

    public void Dispose()
    {
        _root.Dispose();
        _outside.Dispose();
    }

    private string Write(string relativePath, int size = 1)
    {
        var path = _root.Combine(relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, new byte[size]);
        return path;
    }

    private static void CreateJunction(string link, string target)
    {
        // Junction oluşturmak yönetici yetkisi gerektirmez.
        using var process = Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "cmd.exe"))
        {
            ArgumentList = { "/c", "mklink", "/J", link, target },
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
        })!;
        process.WaitForExit();
    }
}
