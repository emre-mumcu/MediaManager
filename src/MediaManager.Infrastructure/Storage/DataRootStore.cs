using System.Globalization;
using System.Security.AccessControl;
using System.Security.Principal;
using MediaManager.Application.Storage;
using MediaManager.Infrastructure.Persistence;
using Microsoft.Extensions.Logging;

namespace MediaManager.Infrastructure.Storage;

/// <inheritdoc cref="IDataRootStore"/>
internal sealed class DataRootStore(DataRootLocation location, ILogger<DataRootStore> logger) : IDataRootStore
{
    /// <summary>Bir klasörde listelenen en fazla alt klasör.</summary>
    internal const int MaxEntries = 500;

    internal const string DataFolderName = "Data";

    private const string ProbeFileName = ".mm-write-test";

    public DataRootContent Inspect(string path)
    {
        try
        {
            if (!Directory.Exists(path))
            {
                return DataRootContent.Missing;
            }

            if (File.Exists(Path.Combine(path, DataFolderName, SqliteDatabase.FileName)))
            {
                return DataRootContent.MediaManagerData;
            }

            return Directory.EnumerateFileSystemEntries(path).Any() ? DataRootContent.Other : DataRootContent.Empty;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // İçine bakılamayan klasör veri kökü olarak kullanılamaz.
            return DataRootContent.Other;
        }
    }

    public bool IsNetworkPath(string path)
    {
        if (path.StartsWith(@"\\", StringComparison.Ordinal))
        {
            return true;
        }

        try
        {
            return Path.GetPathRoot(path) is { Length: > 0 } root && new DriveInfo(root).DriveType == DriveType.Network;
        }
        catch (ArgumentException)
        {
            return false;
        }
    }

    public bool TryPrepare(string path, bool restrictPermissions)
    {
        try
        {
            Directory.CreateDirectory(path);
            if (restrictPermissions)
            {
                Restrict(path);
            }

            var probe = Path.Combine(path, ProbeFileName);
            File.WriteAllText(probe, string.Empty);
            File.Delete(probe);
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or PrivilegeNotHeldException)
        {
            logger.LogWarning(exception, "Veri kökü hazırlanamadı: {Path}", path);
            return false;
        }
    }

    public IReadOnlyList<string> History() => DataRootLocationFile.Read(location.LocationFile).History;

    public void Select(string path) => DataRootLocationFile.Select(location.LocationFile, path, location.DefaultRoot);

    public FolderListing Browse(string? path)
    {
        if (path is null)
        {
            var drives = DriveInfo.GetDrives()
                .Where(drive => drive.DriveType is DriveType.Fixed or DriveType.Removable && drive.IsReady)
                .Select(drive => new FolderEntry(drive.Name, drive.RootDirectory.FullName))
                .ToList();
            return new FolderListing(null, null, drives, Unavailable: false);
        }

        string? parent = null;
        try
        {
            // Sondaki ayırıcı kaldırılmadan GetParent klasörün kendisini döndürür.
            path = FolderPaths.Normalize(path);
            parent = Directory.GetParent(path)?.FullName;
            if (IsNetworkPath(path))
            {
                return new FolderListing(path, parent, [], Unavailable: true);
            }

            var comparer = StringComparer.Create(CultureInfo.CurrentCulture, ignoreCase: true);
            var folders = new DirectoryInfo(path)
                .EnumerateDirectories()
                .Where(directory => (directory.Attributes & (FileAttributes.Hidden | FileAttributes.System)) == 0)
                .Select(directory => new FolderEntry(directory.Name, directory.FullName))
                .OrderBy(entry => entry.Name, comparer)
                .Take(MaxEntries)
                .ToList();
            return new FolderListing(path, parent, folders, Unavailable: false);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or System.Security.SecurityException or ArgumentException)
        {
            return new FolderListing(path, parent, [], Unavailable: true);
        }
    }

    /// <summary>
    /// Devralmayı kapatır; yalnızca SYSTEM ve Administrators (tam denetim) ile uygulamanın çalıştığı hesap (değiştirme) erişir.
    /// <c>deploy/common.ps1</c> içindeki <c>Protect-DataRoot</c> ile aynı kural (Risks S7).
    /// </summary>
    private static void Restrict(string path)
    {
        const InheritanceFlags inherit = InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit;
        var security = new DirectorySecurity();
        security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
        security.AddAccessRule(new FileSystemAccessRule(
            new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null), FileSystemRights.FullControl, inherit, PropagationFlags.None, AccessControlType.Allow));
        security.AddAccessRule(new FileSystemAccessRule(
            new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null), FileSystemRights.FullControl, inherit, PropagationFlags.None, AccessControlType.Allow));

        using var identity = WindowsIdentity.GetCurrent();
        if (identity.User is { } user)
        {
            security.AddAccessRule(new FileSystemAccessRule(user, FileSystemRights.Modify, inherit, PropagationFlags.None, AccessControlType.Allow));
        }

        new DirectoryInfo(path).SetAccessControl(security);
    }
}
