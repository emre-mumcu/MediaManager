using MediaManager.Application.Abstractions;
using MediaManager.Application.Backup;
using MediaManager.Application.Users;
using MediaManager.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace MediaManager.Application.Tests.Backup;

/// <summary>Geri yükleme kuralları (İB 10.5): yalnızca SuperAdmin, doğrulama, parola ve 2FA sıfırlama onayı; hazırlık başarısızsa bakım modu kapanır.</summary>
public sealed class RestoreServiceTests
{
    private const string FileName = "mm-backup-20261206-030000.zip";
    private static readonly DateTime Now = new(2026, 12, 6, 3, 0, 0, DateTimeKind.Utc);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Rules_are_checked_before_maintenance_starts()
    {
        using var database = await TestDatabase.CreateAsync();
        await using var context = database.CreateContext();
        var admin = Guid.NewGuid();
        var superAdmin = Guid.NewGuid();
        var stager = new FakeStager();
        var maintenance = new FakeMaintenance();

        RestoreService Service(Guid user) => new(
            stager,
            new BackupService(context, null!, null!, null!, new RecordingJobQueue(), TestOptions.Monitor(new BackupOptions { Directory = @"E:\Yedek" }), TimeProvider.System),
            new RestoreCoordinator(new ServiceCollection().BuildServiceProvider().GetRequiredService<IServiceScopeFactory>(), maintenance, new FakeRestarter(), NullLogger<RestoreCoordinator>.Instance),
            new FixedUserAccounts(User(admin, AppRoles.Admin), User(superAdmin, AppRoles.SuperAdmin)),
            new FixedCurrentUser(user));

        Assert.Equal(RestoreError.Forbidden, await Service(admin).StartAsync(FileName, null, true, Ct));
        var service = Service(superAdmin);
        Assert.Equal(RestoreError.NotFound, await service.StartAsync("baska.zip", null, true, Ct));

        stager.Inspection = new RestoreInspection(false, true, false, true, false);
        Assert.Equal(RestoreError.Corrupt, await service.StartAsync(FileName, null, false, Ct));
        stager.Inspection = new RestoreInspection(true, false, false, true, false);
        Assert.Equal(RestoreError.NewerVersion, await service.StartAsync(FileName, null, false, Ct));
        stager.Inspection = new RestoreInspection(true, true, true, false, false);
        Assert.Equal(RestoreError.WrongPassword, await service.StartAsync(FileName, "yanlış", false, Ct));
        Assert.Equal(RestoreError.ConfirmationRequired, await service.StartAsync(FileName, null, false, Ct));
        Assert.False(maintenance.IsActive);

        // Onaylı başlatma: bakım modu açılır; hazırlık başarısız olursa (servis yok) kapanır ve hata saklanır.
        var coordinator = new RestoreCoordinator(
            new ServiceCollection().BuildServiceProvider().GetRequiredService<IServiceScopeFactory>(), maintenance, new FakeRestarter(), NullLogger<RestoreCoordinator>.Instance);
        Assert.True(coordinator.TryStart(new RestoreRequest(@"E:\Yedek\" + FileName, null, superAdmin)));
        Assert.True(maintenance.Entered);
        await coordinator.Current!;
        Assert.False(maintenance.IsActive);
        Assert.NotNull(coordinator.LastError);
        Assert.True(coordinator.TryStart(new RestoreRequest(@"E:\Yedek\" + FileName, null, superAdmin)));
        await coordinator.Current!;
    }

    private static UserAccountInfo User(Guid id, string role) => new(id, role, role, role, true, null, null, false, Now, null);

    private sealed class FakeStager : IRestoreStager
    {
        public RestoreInspection Inspection { get; set; } = new(true, true, false, true, false);

        public IReadOnlyList<RestorableBackup> List(string directory) => [];

        public string? Resolve(string directory, string fileName) => fileName == FileName ? Path.Combine(directory, fileName) : null;

        public Task<RestoreInspection> InspectAsync(string path, string? password, CancellationToken cancellationToken) =>
            Task.FromResult(Inspection with { PasswordAccepted = Inspection.PasswordAccepted && password is not null });

        public Task StageAsync(RestoreRequest request, string? preRestoreBackupPath, CancellationToken cancellationToken) => Task.CompletedTask;
    }

    private sealed class FakeMaintenance : IMaintenanceMode
    {
        public bool IsActive { get; private set; }

        public bool Entered { get; private set; }

        public void Enter() => IsActive = Entered = true;

        public void Exit() => IsActive = false;
    }

    private sealed class FakeRestarter : IApplicationRestarter
    {
        public void Restart() => throw new InvalidOperationException("Yeniden başlatılmamalı");
    }
}
