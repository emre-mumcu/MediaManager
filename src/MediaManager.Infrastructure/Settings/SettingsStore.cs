using System.Text.Json;
using MediaManager.Application.Abstractions;
using MediaManager.Application.Artworks;
using MediaManager.Application.Playback;
using MediaManager.Application.Scanning;
using MediaManager.Application.Settings;
using MediaManager.Domain.Operations;
using MediaManager.Infrastructure.Streaming;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace MediaManager.Infrastructure.Settings;

/// <inheritdoc cref="ISettingsStore"/>
internal sealed class SettingsStore(IMediaDbContext db, IConfiguration configuration, DatabaseSettingsSource source, TimeProvider timeProvider)
    : ISettingsStore
{
    public EditableSettings Current()
    {
        var playback = Bind<PlaybackOptions>(PlaybackOptions.SectionName);
        var streaming = Bind<StreamingOptions>(StreamingOptions.SectionName);
        var artwork = Bind<ArtworkOptions>(ArtworkOptions.SectionName);
        var scanning = Bind<ScanningOptions>(ScanningOptions.SectionName);
        return new EditableSettings(
            playback.ResumeMinimumPercent,
            playback.CompletedPercent,
            streaming.MaxTranscodes,
            streaming.MaxSessions,
            streaming.MaxSessionsPerUser,
            EncoderFrom(streaming.Encoder),
            streaming.MinimumFreeDiskGigabytes,
            artwork.FrameSeconds,
            scanning.MissingRetentionDays,
            scanning.BackgroundEnabled);
    }

    public async Task SaveAsync(EditableSettings settings, Guid? userId, CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow().UtcDateTime;
        await WriteAsync(PlaybackOptions.SectionName, new { settings.ResumeMinimumPercent, settings.CompletedPercent }, now, userId, cancellationToken);
        await WriteAsync(StreamingOptions.SectionName, new
        {
            settings.MaxTranscodes,
            settings.MaxSessions,
            settings.MaxSessionsPerUser,
            Encoder = EncoderValue(settings.Encoder),
            settings.MinimumFreeDiskGigabytes,
        }, now, userId, cancellationToken);
        await WriteAsync(ArtworkOptions.SectionName, new { FrameSeconds = settings.ArtworkFrameSeconds }, now, userId, cancellationToken);
        await WriteAsync(ScanningOptions.SectionName, new
        {
            settings.MissingRetentionDays,
            BackgroundEnabled = settings.BackgroundScanEnabled,
        }, now, userId, cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
        source.Provider?.Refresh();
    }

    public async Task SaveSectionAsync(string section, object value, Guid? userId, CancellationToken cancellationToken)
    {
        await WriteAsync(section, value, timeProvider.GetUtcNow().UtcDateTime, userId, cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
        source.Provider?.Refresh();
    }

    internal static EncoderChoice EncoderFrom(string? value) => value?.ToUpperInvariant() switch
    {
        "NVENC" => EncoderChoice.Nvenc,
        "LIBX264" => EncoderChoice.Software,
        _ => EncoderChoice.Auto,
    };

    internal static string EncoderValue(EncoderChoice choice) => choice switch
    {
        EncoderChoice.Nvenc => "nvenc",
        EncoderChoice.Software => "libx264",
        _ => "auto",
    };

    private T Bind<T>(string section)
        where T : new() => configuration.GetSection(section).Get<T>() ?? new T();

    private async Task WriteAsync(string key, object value, DateTime now, Guid? userId, CancellationToken cancellationToken)
    {
        var json = JsonSerializer.Serialize(value);
        var setting = await db.ServerSettings.SingleOrDefaultAsync(s => s.Key == key, cancellationToken);
        if (setting is null)
        {
            db.ServerSettings.Add(new ServerSetting(key, json, now, userId));
        }
        else
        {
            setting.Update(json, now, userId);
        }
    }
}
