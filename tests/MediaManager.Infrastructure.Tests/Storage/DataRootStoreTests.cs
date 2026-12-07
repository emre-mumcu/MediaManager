using System.Security.AccessControl;
using System.Security.Principal;
using MediaManager.Application.Storage;
using MediaManager.Infrastructure.Storage;
using MediaManager.Testing;
using Microsoft.Extensions.Logging.Abstractions;

namespace MediaManager.Infrastructure.Tests.Storage;

/// <summary>Veri kökü seçim dosyası ve klasör işlemleri (ADR-0037), geçici klasörlerde.</summary>
public sealed class DataRootStoreTests
{
    [Fact]
    public void Location_file_keeps_selection_and_history_and_ignores_unusable_entries()
    {
        using var directory = new TemporaryDirectory();
        var file = directory.Combine("Varsayilan", DataRootLocationFile.FileName);
        var defaultRoot = directory.Combine("Varsayilan");

        Assert.Equal(DataRootLocationFile.Document.Empty, DataRootLocationFile.Read(file));

        DataRootLocationFile.Select(file, @"D:\Veri", defaultRoot);
        DataRootLocationFile.Select(file, @"E:\Öteki", defaultRoot);
        DataRootLocationFile.Select(file, @"d:\veri", defaultRoot);
        var document = DataRootLocationFile.Read(file);
        Assert.Equal(@"d:\veri", document.Selected);
        Assert.Equal([@"d:\veri", @"E:\Öteki"], document.History);

        // Varsayılan köke dönmek seçimi kaldırır; geçmiş korunur.
        DataRootLocationFile.Select(file, defaultRoot, defaultRoot);
        Assert.Null(DataRootLocationFile.Read(file).Selected);
        Assert.Equal(3, DataRootLocationFile.Read(file).History.Count);

        File.WriteAllText(file, """{ "selected": "\\\\NAS\\Veri", "history": ["göreli", null, "F:\\Yedek"] }""");
        var filtered = DataRootLocationFile.Read(file);
        Assert.Null(filtered.Selected);
        Assert.Equal([@"F:\Yedek"], filtered.History);

        File.WriteAllText(file, "{ bozuk");
        Assert.Equal(DataRootLocationFile.Document.Empty, DataRootLocationFile.Read(file));
    }

    [Fact]
    public void History_is_limited()
    {
        using var directory = new TemporaryDirectory();
        var file = directory.Combine(DataRootLocationFile.FileName);
        for (var i = 0; i < DataRootLocationFile.MaxHistory + 3; i++)
        {
            DataRootLocationFile.Select(file, $@"D:\Veri{i}", directory.Path);
        }

        Assert.Equal(DataRootLocationFile.MaxHistory, DataRootLocationFile.Read(file).History.Count);
    }

    [Fact]
    public void Inspect_tells_missing_empty_installed_and_foreign_folders_apart()
    {
        using var directory = new TemporaryDirectory();
        var store = Store(directory);
        Directory.CreateDirectory(directory.Combine("Bos"));
        Directory.CreateDirectory(directory.Combine("Kurulu", "Data"));
        File.WriteAllText(directory.Combine("Kurulu", "Data", "mediamanager.db"), string.Empty);
        Directory.CreateDirectory(directory.Combine("Dolu"));
        File.WriteAllText(directory.Combine("Dolu", "not.txt"), "x");

        Assert.Equal(DataRootContent.Missing, store.Inspect(directory.Combine("Yok")));
        Assert.Equal(DataRootContent.Empty, store.Inspect(directory.Combine("Bos")));
        Assert.Equal(DataRootContent.MediaManagerData, store.Inspect(directory.Combine("Kurulu")));
        Assert.Equal(DataRootContent.Other, store.Inspect(directory.Combine("Dolu")));
        Assert.True(store.IsNetworkPath(@"\\NAS\Veri"));
        Assert.False(store.IsNetworkPath(directory.Path));
    }

    [Fact]
    public void Prepare_creates_the_folder_and_restricts_access()
    {
        using var directory = new TemporaryDirectory();
        var target = directory.Combine("Yeni", "Veri");

        Assert.True(Store(directory).TryPrepare(target, restrictPermissions: true));

        Assert.True(Directory.Exists(target));
        Assert.Empty(Directory.EnumerateFileSystemEntries(target));
        var security = new DirectoryInfo(target).GetAccessControl();
        Assert.True(security.AreAccessRulesProtected);
        var identities = security.GetAccessRules(includeExplicit: true, includeInherited: true, typeof(SecurityIdentifier))
            .Cast<FileSystemAccessRule>()
            .Select(rule => (SecurityIdentifier)rule.IdentityReference)
            .ToHashSet();
        using var current = WindowsIdentity.GetCurrent();
        Assert.Equal(
            new HashSet<SecurityIdentifier>
            {
                new(WellKnownSidType.LocalSystemSid, null),
                new(WellKnownSidType.BuiltinAdministratorsSid, null),
                current.User!,
            },
            identities);
    }

    [Fact]
    public void Browse_lists_drives_and_visible_subfolders_in_order()
    {
        using var directory = new TemporaryDirectory();
        var store = Store(directory);
        Directory.CreateDirectory(directory.Combine("şubat"));
        Directory.CreateDirectory(directory.Combine("Ağustos"));
        Directory.CreateDirectory(directory.Combine("zeytin"));
        var hidden = Directory.CreateDirectory(directory.Combine("gizli"));
        hidden.Attributes |= FileAttributes.Hidden;
        File.WriteAllText(directory.Combine("dosya.txt"), "x");

        var drives = store.Browse(null);
        Assert.Null(drives.Path);
        Assert.Contains(drives.Folders, drive => string.Equals(drive.Path, Path.GetPathRoot(directory.Path), StringComparison.OrdinalIgnoreCase));

        var listing = WithCulture("tr-TR", () => store.Browse(directory.Path + Path.DirectorySeparatorChar));
        Assert.False(listing.Unavailable);
        Assert.Equal(directory.Path, listing.Path);
        Assert.Equal(Path.GetDirectoryName(directory.Path), listing.Parent);
        Assert.Equal(["Ağustos", "şubat", "zeytin"], listing.Folders.Select(folder => folder.Name));

        var missing = store.Browse(directory.Combine("yok"));
        Assert.True(missing.Unavailable);
        Assert.Equal(directory.Path, missing.Parent);
    }

    private static DataRootStore Store(TemporaryDirectory directory) => new(
        new DataRootLocation(directory.Path, directory.Path, directory.Combine(DataRootLocationFile.FileName), DataRootSource.Default),
        NullLogger<DataRootStore>.Instance);

    private static T WithCulture<T>(string culture, Func<T> action)
    {
        var previous = System.Globalization.CultureInfo.CurrentCulture;
        System.Globalization.CultureInfo.CurrentCulture = new System.Globalization.CultureInfo(culture);
        try
        {
            return action();
        }
        finally
        {
            System.Globalization.CultureInfo.CurrentCulture = previous;
        }
    }
}
