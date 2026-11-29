using System.Text.Json.Nodes;
using MediaManager.Infrastructure.Configuration;
using MediaManager.Infrastructure.FFmpeg;
using MediaManager.Infrastructure.Processes;
using MediaManager.Testing;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace MediaManager.Infrastructure.Tests.FFmpeg;

/// <summary>Kurulum sihirbazının FFmpeg denetimi ve kaydı (İB 5.2): yeniden başlatmadan uygulanır.</summary>
public sealed class FfmpegConfigurationTests : IDisposable
{
    private readonly WindowsJobObject _jobObject = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Checking_a_folder_does_not_change_the_current_configuration()
    {
        using var database = await TestDatabase.CreateAsync(migrate: false);
        using var empty = new TemporaryDirectory();
        var (configuration, _) = Create(database, configuredDirectory: empty.Path);

        var check = await configuration.CheckAsync(@"Q:\Olmayan\Klasor", Ct);

        Assert.False(check.IsAvailable);
        Assert.False((await configuration.GetCurrentAsync(Ct)).IsAvailable);
        Assert.False(File.Exists(Path.Combine(database.Paths.Data, LocalSettingsFile.FileName)));
    }

    [Fact]
    public async Task Saving_writes_local_settings_and_applies_without_restart()
    {
        Assert.SkipUnless(FfmpegTestEnvironment.IsAvailable, FfmpegTestEnvironment.SkipReason);
        using var database = await TestDatabase.CreateAsync(migrate: false);
        using var empty = new TemporaryDirectory();
        var (configuration, environment) = Create(database, configuredDirectory: empty.Path);
        Assert.False((await environment.GetStatusAsync()).IsAvailable);

        var saved = await configuration.SaveAsync(FfmpegTestEnvironment.Directory, Ct);

        Assert.True(saved.IsAvailable);
        Assert.Equal(FfmpegTestEnvironment.Directory, saved.Directory, ignoreCase: true);
        Assert.True((await environment.GetStatusAsync()).IsAvailable);
        var json = JsonNode.Parse(await File.ReadAllTextAsync(Path.Combine(database.Paths.Data, LocalSettingsFile.FileName), Ct))!;
        Assert.Equal(FfmpegTestEnvironment.Directory, (string?)json["MediaManager"]!["FFmpeg"]!["Directory"]);
    }

    public void Dispose() => _jobObject.Dispose();

    private (FfmpegConfiguration Configuration, FfmpegEnvironment Environment) Create(TestDatabase database, string? configuredDirectory)
    {
        var environment = new FfmpegEnvironment(
            Options.Create(new FfmpegOptions { Directory = configuredDirectory }),
            new ProcessRunner(_jobObject),
            NullLogger<FfmpegEnvironment>.Instance);
        return (new FfmpegConfiguration(environment, database.Paths, NullLogger<FfmpegConfiguration>.Instance), environment);
    }
}
