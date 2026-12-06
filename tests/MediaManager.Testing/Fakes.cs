using System.Collections.Concurrent;
using MediaManager.Application.Abstractions;
using MediaManager.Application.Jobs;
using MediaManager.Domain.Libraries;
using MediaManager.Domain.Media;
using MediaManager.Domain.Operations;

namespace MediaManager.Testing;

/// <summary>Bellekte dosya sistemi; klasörler ve dosyalar test içinden tanımlanır.</summary>
public sealed class FakeMediaFileSystem : IMediaFileSystem
{
    private readonly Dictionary<string, List<FileEntry>> _folders = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _detached = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _denied = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _mappedDrives = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, ManualResetEventSlim> _hanging = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<(string Folder, string Path), string> _contents = new(FolderPathComparer.Instance);
    private readonly HashSet<(string Folder, string Path)> _unreadable = new(FolderPathComparer.Instance);

    /// <summary>
    /// Dosya ekler veya günceller. <c>content</c> parmak izini belirler: aynı içerik ve boyuttaki dosyalar aynı parmak izini verir
    /// (taşınma taklidi); verilmezse yol kullanılır, yani her dosya farklıdır.
    /// </summary>
    public FakeMediaFileSystem AddFile(string folder, string relativePath, long size = 1000, DateTime? modified = null, string? content = null)
    {
        if (content is null)
        {
            _contents.Remove((folder, relativePath));
        }
        else
        {
            _contents[(folder, relativePath)] = content;
        }

        if (!_folders.TryGetValue(folder, out var files))
        {
            _folders[folder] = files = [];
        }

        files.RemoveAll(file => string.Equals(file.RelativePath, relativePath, StringComparison.OrdinalIgnoreCase));
        files.Add(new FileEntry(relativePath, size, modified ?? new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc)));
        return this;
    }

    public FakeMediaFileSystem AddEmptyFolder(string folder)
    {
        _folders.TryAdd(folder, []);
        return this;
    }

    public void RemoveFolder(string folder) => _folders.Remove(folder);

    /// <summary>Dosyayı siler (taşınma veya kaybolma taklidi).</summary>
    public FakeMediaFileSystem RemoveFile(string folder, string relativePath)
    {
        if (_folders.TryGetValue(folder, out var files))
        {
            files.RemoveAll(file => string.Equals(file.RelativePath, relativePath, StringComparison.OrdinalIgnoreCase));
        }

        return this;
    }

    /// <summary>Dosya listelenir ama içeriği okunamaz (parmak izi hesaplanamaz).</summary>
    public FakeMediaFileSystem Unreadable(string folder, string relativePath)
    {
        _unreadable.Add((folder, relativePath));
        return this;
    }

    /// <summary>Hesaplanan parmak izleri (dosya okuma sayısı).</summary>
    public int FingerprintsComputed { get; private set; }

    /// <summary>Diski çıkarır: klasör ve dosyaları kayıtlı kalır ama erişilemez (USB çıkarma taklidi).</summary>
    public FakeMediaFileSystem Detach(string folder)
    {
        _detached.Add(folder);
        return this;
    }

    /// <summary>Diski yeniden takar.</summary>
    public FakeMediaFileSystem Attach(string folder)
    {
        _detached.Remove(folder);
        return this;
    }

    /// <summary>Klasör var ama okunamaz (izin yok).</summary>
    public FakeMediaFileSystem Deny(string folder)
    {
        _denied.Add(folder);
        return this;
    }

    /// <summary>Bu sürücü harfiyle başlayan yollar eşlenmiş ağ sürücüsü sayılır (ör. <c>Z:</c>).</summary>
    public FakeMediaFileSystem MapNetworkDrive(string driveLetter)
    {
        _mappedDrives.Add(driveLetter);
        return this;
    }

    /// <summary>Bu klasörün yoklaması <paramref name="release"/> serbest bırakılana kadar takılır (yanıt vermeyen ağ yolu).</summary>
    public FakeMediaFileSystem Hang(string folder, ManualResetEventSlim release)
    {
        _hanging[folder] = release;
        return this;
    }

    public SourceStatus ProbeFolder(string path)
    {
        if (_hanging.TryGetValue(path, out var release))
        {
            release.Wait();
        }

        return !DirectoryExists(path) ? SourceStatus.Offline
            : _denied.Contains(path) ? SourceStatus.AccessDenied
            : SourceStatus.Online;
    }

    public bool IsMappedNetworkDrive(string path) =>
        _mappedDrives.Any(drive => path.StartsWith(drive, StringComparison.OrdinalIgnoreCase));

    public bool DirectoryExists(string path) => _folders.ContainsKey(path) && !_detached.Contains(path);

    public IEnumerable<FileEntry> EnumerateFiles(string root, CancellationToken cancellationToken) =>
        DirectoryExists(root) && _folders.TryGetValue(root, out var files) ? files.ToList() : throw new DirectoryNotFoundException(root);

    public FileEntry? GetFile(string root, string relativePath) =>
        _folders.TryGetValue(root, out var files)
            ? files.SingleOrDefault(file => string.Equals(file.RelativePath, relativePath, StringComparison.OrdinalIgnoreCase))
            : null;

    public string? ComputeFingerprint(string root, string relativePath)
    {
        FingerprintsComputed++;
        if (_unreadable.Contains((root, relativePath)) || GetFile(root, relativePath) is not { } file)
        {
            return null;
        }

        var content = _contents.TryGetValue((root, relativePath), out var value) ? value : relativePath;
        return Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes($"{file.SizeBytes}|{content}")))[..16];
    }

    /// <summary>Metin dosyasının içeriği <c>AddFile(..., content:)</c> ile verilen metindir.</summary>
    public string? ReadText(string root, string relativePath, int maxBytes) =>
        GetFile(root, relativePath) is not null && !_unreadable.Contains((root, relativePath))
        && _contents.TryGetValue((root, relativePath), out var text) && text.Length <= maxBytes
            ? text
            : null;

    public IReadOnlyList<FileEntry> ListFiles(string root, string relativeDirectory) =>
        _folders.TryGetValue(root, out var files) && DirectoryExists(root)
            ? files.Where(file => string.Equals(Path.GetDirectoryName(file.RelativePath) ?? string.Empty, relativeDirectory, StringComparison.OrdinalIgnoreCase)).ToList()
            : [];

    private sealed class FolderPathComparer : IEqualityComparer<(string Folder, string Path)>
    {
        public static readonly FolderPathComparer Instance = new();

        public bool Equals((string Folder, string Path) x, (string Folder, string Path) y) =>
            string.Equals(x.Folder, y.Folder, StringComparison.OrdinalIgnoreCase) && string.Equals(x.Path, y.Path, StringComparison.OrdinalIgnoreCase);

        public int GetHashCode((string Folder, string Path) obj) =>
            HashCode.Combine(StringComparer.OrdinalIgnoreCase.GetHashCode(obj.Folder), StringComparer.OrdinalIgnoreCase.GetHashCode(obj.Path));
    }
}

/// <summary>Tam yola göre önceden tanımlanmış sonuçlar döndüren analiz aracı.</summary>
public sealed class FakeMediaProbe(bool available = true) : IMediaProbe
{
    private readonly ConcurrentDictionary<string, ProbeResult> _results = new(StringComparer.OrdinalIgnoreCase);

    public ConcurrentBag<string> ProbedPaths { get; } = [];

    public FakeMediaProbe Returns(string fullPath, ProbeResult result)
    {
        _results[fullPath] = result;
        return this;
    }

    public Task<bool> IsAvailableAsync(CancellationToken cancellationToken) => Task.FromResult(available);

    public Task<ProbeResult> ProbeAsync(string fullPath, CancellationToken cancellationToken)
    {
        ProbedPaths.Add(fullPath);
        return Task.FromResult(_results.TryGetValue(fullPath, out var result)
            ? result
            : new ProbeResult(null, "matroska,webm", TimeSpan.FromMinutes(1), null, [new MediaStream(0, MediaStreamType.Video, "h264")]));
    }
}

/// <summary>Kuyruğa alınan işleri kaydeder; aynı tür ve hedef için ikinci kaydı oluşturmaz (gerçek kuyruk gibi).</summary>
public sealed class RecordingJobQueue : IJobQueue
{
    public List<(JobKind Kind, Guid? TargetId)> Enqueued { get; } = [];

    public Task<Guid> EnqueueAsync(JobKind kind, JobPriority priority, Guid? targetId, Guid? requestedByUserId, CancellationToken cancellationToken)
    {
        if (!Enqueued.Contains((kind, targetId)))
        {
            Enqueued.Add((kind, targetId));
        }

        return Task.FromResult(Guid.CreateVersion7());
    }
}

/// <summary>Sıralamayı zorlamayan yazma kapısı (tek iş parçacıklı testler için).</summary>
public sealed class PassThroughWriteGate : IDbWriteGate
{
    public Task<IAsyncDisposable> AcquireAsync(CancellationToken cancellationToken) => Task.FromResult<IAsyncDisposable>(new Nothing());

    private sealed class Nothing : IAsyncDisposable
    {
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}

/// <summary>Bildirilen ilerlemeleri saklar.</summary>
public sealed class RecordingProgress : IJobProgress
{
    public List<(double Progress, JobMessage? Message)> Reports { get; } = [];

    public void Report(double progress, JobMessage? message) => Reports.Add((progress, message));
}

/// <summary>Sabit kullanıcı.</summary>
public sealed class FixedCurrentUser(Guid userId) : ICurrentUser
{
    public Guid UserId { get; } = userId;
}

/// <summary>Sabit zaman döndüren saat.</summary>
public sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
{
    public DateTimeOffset Now { get; set; } = now;

    public override DateTimeOffset GetUtcNow() => Now;
}

/// <summary>Sabit kullanıcı listesi döndüren hesap deposu; yalnızca listeleme ve arama desteklenir.</summary>
public sealed class FixedUserAccounts(params UserAccountInfo[] users) : IUserAccounts
{
    public Task<IReadOnlyList<UserAccountInfo>> ListAsync(CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<UserAccountInfo>>(users);

    public Task<UserAccountInfo?> FindAsync(Guid userId, CancellationToken cancellationToken) =>
        Task.FromResult(users.SingleOrDefault(user => user.Id == userId));

    public Task<UserAccountInfo?> FindByUserNameAsync(string userName, CancellationToken cancellationToken) =>
        Task.FromResult(users.SingleOrDefault(user => string.Equals(user.UserName, userName, StringComparison.OrdinalIgnoreCase)));

    public Task<bool> AnyAsync(CancellationToken cancellationToken) => Task.FromResult(users.Length > 0);

    public Task<AccountResult> CreateAsync(NewUserAccount account, CancellationToken cancellationToken) => throw new NotSupportedException();

    public Task<Guid?> FirstInRoleAsync(string role, CancellationToken cancellationToken) => throw new NotSupportedException();

    public Task<Application.Security.AccessProfile?> GetAccessProfileAsync(Guid userId, CancellationToken cancellationToken) => throw new NotSupportedException();

    public Task<IReadOnlyList<AccountError>> ChangePasswordAsync(Guid userId, string currentPassword, string newPassword, CancellationToken cancellationToken) =>
        throw new NotSupportedException();

    public Task<IReadOnlyList<AccountError>> UpdateAsync(Guid userId, UserAccountUpdate update, CancellationToken cancellationToken) =>
        throw new NotSupportedException();

    public Task<IReadOnlyList<AccountError>> SetTemporaryPasswordAsync(Guid userId, string password, CancellationToken cancellationToken) =>
        throw new NotSupportedException();

    public Task DeleteAsync(Guid userId, CancellationToken cancellationToken) => throw new NotSupportedException();
}

/// <summary>Testlerde sık kurulan Application servisleri.</summary>
public static class TestServices
{
    /// <summary>Yerel metadata birleştirme (NFO'lar <paramref name="fileSystem"/>'den okunur).</summary>
    public static Application.Metadata.LocalMetadataService Metadata(IMediaDbContext db, IMediaFileSystem fileSystem, DateTime nowUtc) =>
        new(db, fileSystem, new PassThroughWriteGate(), new FixedTimeProvider(new DateTimeOffset(nowUtc)),
            Microsoft.Extensions.Logging.Abstractions.NullLogger<Application.Metadata.LocalMetadataService>.Instance);

    /// <summary>SQLite FTS5 arama indeksi (İB 9.1).</summary>
    public static Application.Search.ISearchIndex SearchIndex(Infrastructure.Persistence.MediaDbContext context) => new Infrastructure.Search.Fts5SearchIndex(context);
}
