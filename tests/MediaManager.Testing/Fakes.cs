using System.Collections.Concurrent;
using MediaManager.Application.Abstractions;
using MediaManager.Application.Jobs;
using MediaManager.Domain.Media;
using MediaManager.Domain.Operations;

namespace MediaManager.Testing;

/// <summary>Bellekte dosya sistemi; klasörler ve dosyalar test içinden tanımlanır.</summary>
public sealed class FakeMediaFileSystem : IMediaFileSystem
{
    private readonly Dictionary<string, List<FileEntry>> _folders = new(StringComparer.OrdinalIgnoreCase);

    public FakeMediaFileSystem AddFile(string folder, string relativePath, long size = 1000, DateTime? modified = null)
    {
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

    public bool DirectoryExists(string path) => _folders.ContainsKey(path);

    public IEnumerable<FileEntry> EnumerateFiles(string root, CancellationToken cancellationToken) =>
        _folders.TryGetValue(root, out var files) ? files.ToList() : throw new DirectoryNotFoundException(root);

    public FileEntry? GetFile(string root, string relativePath) =>
        _folders.TryGetValue(root, out var files)
            ? files.SingleOrDefault(file => string.Equals(file.RelativePath, relativePath, StringComparison.OrdinalIgnoreCase))
            : null;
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
