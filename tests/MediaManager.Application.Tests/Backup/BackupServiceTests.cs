using MediaManager.Application.Audit;
using MediaManager.Application.Backup;
using MediaManager.Application.Scanning;
using MediaManager.Application.Settings;
using MediaManager.Domain.Libraries;
using MediaManager.Domain.Operations;
using MediaManager.Infrastructure.Persistence;
using MediaManager.Testing;
using Microsoft.EntityFrameworkCore;

namespace MediaManager.Application.Tests.Backup;

/// <summary>Yedekleme servisi (İB 10.4): kayıt, saklama politikası, hata kaydı, ayar ve parola doğrulaması, zamanlama.</summary>
public sealed class BackupServiceTests
{
    private static readonly DateTime Now = new(2026, 12, 6, 3, 0, 0, DateTimeKind.Utc);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Successful_backups_are_recorded_and_only_the_newest_N_are_kept()
    {
        using var database = await TestDatabase.CreateAsync();
        var archiver = new FakeArchiver();
        var time = new FixedTimeProvider(Now);
        await using var context = database.CreateContext();
        var service = Service(context, archiver, time, new BackupOptions { KeepCount = 2 });

        for (var i = 0; i < 3; i++)
        {
            time.Now = Now.AddHours(i);
            await service.RunAsync(BackupKind.Scheduled, null, null, Ct);
        }

        var records = await context.BackupRecords.OrderBy(r => r.CreatedAt).ToListAsync(Ct);
        Assert.Equal([Now.AddHours(1), Now.AddHours(2)], records.Select(r => r.CreatedAt));
        Assert.All(records, r => Assert.Equal(BackupStatus.Verified, r.Status));
        Assert.Equal([archiver.Created[0]], archiver.Deleted);
        Assert.Equal(3, await context.AuditLog.CountAsync(e => e.Action == AuditActions.BackupCreated && e.Actor == AuditActor.System, Ct));
    }

    [Fact]
    public async Task Failed_backup_is_recorded_audited_and_rethrown()
    {
        using var database = await TestDatabase.CreateAsync();
        var user = await database.CreateUserAsync();
        await using var context = database.CreateContext();
        var service = Service(context, new FakeArchiver { Failure = new IOException("disk dolu") }, new FixedTimeProvider(Now), new BackupOptions());

        await Assert.ThrowsAsync<IOException>(() => service.RunAsync(BackupKind.Manual, user, null, Ct));

        var record = await context.BackupRecords.SingleAsync(Ct);
        Assert.Equal((BackupStatus.Failed, "disk dolu", BackupKind.Manual), (record.Status, record.Error, record.Kind));
        Assert.Equal(AuditActions.BackupFailed, (await context.AuditLog.SingleAsync(Ct)).Action);
    }

    [Fact]
    public async Task Settings_reject_relative_paths_and_library_folders_and_password_rules_apply()
    {
        using var database = await TestDatabase.CreateAsync();
        var user = await database.CreateUserAsync();
        await using var context = database.CreateContext();
        var library = MediaLibrary.Create("Filmler", LibraryKind.Movies, Now);
        library.AddFolder(@"D:\Medya\Filmler", Now);
        context.MediaLibraries.Add(library);
        await context.SaveChangesAsync(Ct);
        var store = new FakeSettingsStore();
        var password = new FakePassword();
        var service = Service(context, new FakeArchiver(), new FixedTimeProvider(Now), new BackupOptions(), store, password);

        Assert.Equal(["Backup.Error.DirectoryNotAbsolute"], await service.SaveSettingsAsync(new BackupSettings("Yedekler", 7, 24), user, null, Ct));
        Assert.Equal(["Backup.Error.DirectoryInLibrary"], await service.SaveSettingsAsync(new BackupSettings(@"D:\Medya\Filmler\yedek", 7, 24), user, null, Ct));
        Assert.Equal(["Backup.Error.DirectoryInLibrary"], await service.SaveSettingsAsync(new BackupSettings(@"D:\Medya", 7, 24), user, null, Ct));
        Assert.Equal(["Backup.Error.KeepCount", "Backup.Error.Interval"], await service.SaveSettingsAsync(new BackupSettings(null, 0, -1), user, null, Ct));
        Assert.Null(store.Saved);

        Assert.Empty(await service.SaveSettingsAsync(new BackupSettings(@"E:\Yedekler", 5, 0), user, "192.168.1.2", Ct));
        Assert.Equal(BackupOptions.SectionName, store.Saved?.Section);

        Assert.Equal("Backup.Error.PasswordLength", await service.SetPasswordAsync("kısa", "kısa", user, null, Ct));
        Assert.Equal("Backup.Error.PasswordMismatch", await service.SetPasswordAsync("uzun-bir-parola-1", "uzun-bir-parola-2", user, null, Ct));
        Assert.Null(password.Value);
        Assert.Null(await service.SetPasswordAsync("uzun-bir-parola-1", "uzun-bir-parola-1", user, null, Ct));
        Assert.Equal("uzun-bir-parola-1", password.Value);
        await service.ClearPasswordAsync(user, null, Ct);
        Assert.Null(password.Value);

        var actions = (await context.AuditLog.Select(e => e.Action).ToListAsync(Ct)).Order(StringComparer.Ordinal);
        Assert.Equal([AuditActions.BackupPasswordCleared, AuditActions.BackupPasswordSet, AuditActions.BackupSettingsChanged], actions);
        Assert.DoesNotContain(await context.AuditLog.Select(e => e.DetailsJson).ToListAsync(Ct), d => d != null && d.Contains("parola", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Scheduler_queues_a_backup_when_the_interval_has_passed()
    {
        using var database = await TestDatabase.CreateAsync();
        await using var context = database.CreateContext();
        var queue = new RecordingJobQueue();

        var result = await new ScanScheduler(context, queue, new FixedTimeProvider(Now), TestOptions.Monitor(new BackupOptions { IntervalHours = 24 }))
            .EnqueueDueAsync(Ct);
        Assert.True(result.BackupQueued);
        Assert.Contains((JobKind.Backup, null), queue.Enqueued);

        context.BackgroundJobs.Add(BackgroundJob.Create(JobKind.Backup, JobPriority.Low, Now.AddHours(-2), null));
        await context.SaveChangesAsync(Ct);
        Assert.False((await new ScanScheduler(context, new RecordingJobQueue(), new FixedTimeProvider(Now), TestOptions.Monitor(new BackupOptions { IntervalHours = 24 }))
            .EnqueueDueAsync(Ct)).BackupQueued);
        Assert.False((await new ScanScheduler(context, new RecordingJobQueue(), new FixedTimeProvider(Now.AddDays(5)), TestOptions.Monitor(new BackupOptions { IntervalHours = 0 }))
            .EnqueueDueAsync(Ct)).BackupQueued);
    }

    private static BackupService Service(
        MediaDbContext context, FakeArchiver archiver, TimeProvider time, BackupOptions options, FakeSettingsStore? store = null, FakePassword? password = null) =>
        new(context, archiver, password ?? new FakePassword(), store ?? new FakeSettingsStore(), new RecordingJobQueue(), TestOptions.Monitor(options), time);

    private sealed class FakeArchiver : IBackupArchiver
    {
        public List<string> Created { get; } = [];

        public List<string> Deleted { get; } = [];

        public Exception? Failure { get; init; }

        public string DefaultDirectory => @"C:\Veri\Backups";

        public Task<(string Path, BackupArchiveResult Result)> CreateAsync(string directory, DateTime createdAtUtc, CancellationToken cancellationToken)
        {
            if (Failure is not null)
            {
                throw Failure;
            }

            var path = Path.Combine(directory, $"mm-backup-{createdAtUtc:HHmmss}.zip");
            Created.Add(path);
            return Task.FromResult((path, new BackupArchiveResult(100, Verified: true, HasPortableKey: false)));
        }

        public Task<bool> VerifyAsync(string path, CancellationToken cancellationToken) => Task.FromResult(true);

        public void Delete(string path) => Deleted.Add(path);
    }

    private sealed class FakePassword : IBackupPassword
    {
        public string? Value { get; private set; }

        public BackupPasswordStatus Status() => new(Value is not null, null);

        public Task SetAsync(string password, DateTime setAtUtc, CancellationToken cancellationToken)
        {
            Value = password;
            return Task.CompletedTask;
        }

        public void Clear() => Value = null;
    }

    private sealed class FakeSettingsStore : ISettingsStore
    {
        public (string Section, object Value)? Saved { get; private set; }

        public EditableSettings Current() => throw new NotSupportedException();

        public Task SaveAsync(EditableSettings settings, Guid? userId, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task SaveSectionAsync(string section, object value, Guid? userId, CancellationToken cancellationToken)
        {
            Saved = (section, value);
            return Task.CompletedTask;
        }
    }
}
