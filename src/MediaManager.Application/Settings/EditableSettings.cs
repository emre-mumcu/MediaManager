namespace MediaManager.Application.Settings;

/// <summary>Transcoding kodlayıcı tercihi (P0 §7 "Encoder seçimi").</summary>
public enum EncoderChoice
{
    /// <summary>NVENC kullanılabiliyorsa NVENC, değilse libx264.</summary>
    Auto,

    /// <summary>Önce NVENC; başarısız olursa libx264.</summary>
    Nvenc,

    /// <summary>Yalnızca yazılım (libx264).</summary>
    Software,
}

/// <summary>
/// Yönetim ekranından değiştirilebilen sunucu ayarları (İB 10.2). Kayıt <c>ServerSetting</c> tablosuna bölüm bölüm yazılır ve
/// yapılandırmanın üstüne biner; başlangıç ayarları (veri dizini, port, FFmpeg yolu) burada değildir.
/// </summary>
public sealed record EditableSettings(
    double ResumeMinimumPercent,
    double CompletedPercent,
    int MaxTranscodes,
    int MaxSessions,
    int MaxSessionsPerUser,
    EncoderChoice Encoder,
    double MinimumFreeDiskGigabytes,
    int ArtworkFrameSeconds,
    int MissingRetentionDays,
    bool BackgroundScanEnabled)
{
    public const int MaxTranscodesLimit = 16;
    public const int MaxSessionsLimit = 64;
    public const int MaxFrameSeconds = 3600;
    public const int MaxRetentionDays = 3650;
    public const double MaxFreeDiskGigabytes = 1000;

    /// <summary>Geçersiz alanların hata anahtarları (UiText <c>Settings.Error.*</c>); geçerliyse boş.</summary>
    public IReadOnlyList<string> Validate()
    {
        var errors = new List<string>();
        if (!(ResumeMinimumPercent > 0 && ResumeMinimumPercent < CompletedPercent && CompletedPercent <= 100))
        {
            errors.Add("Settings.Error.Thresholds");
        }

        if (MaxTranscodes is < 1 or > MaxTranscodesLimit)
        {
            errors.Add("Settings.Error.MaxTranscodes");
        }

        if (MaxSessions is < 1 or > MaxSessionsLimit || MaxSessions < MaxTranscodes)
        {
            errors.Add("Settings.Error.MaxSessions");
        }

        if (MaxSessionsPerUser < 1 || MaxSessionsPerUser > MaxSessions)
        {
            errors.Add("Settings.Error.MaxSessionsPerUser");
        }

        if (!Enum.IsDefined(Encoder))
        {
            errors.Add("Settings.Error.Encoder");
        }

        if (!(MinimumFreeDiskGigabytes >= 0 && MinimumFreeDiskGigabytes <= MaxFreeDiskGigabytes))
        {
            errors.Add("Settings.Error.FreeDisk");
        }

        if (ArtworkFrameSeconds is < 0 or > MaxFrameSeconds)
        {
            errors.Add("Settings.Error.FrameSeconds");
        }

        if (MissingRetentionDays is < 1 or > MaxRetentionDays)
        {
            errors.Add("Settings.Error.Retention");
        }

        return errors;
    }
}

/// <summary>Ayarların geçerli değerini okur ve kalıcı olarak yazar; yazınca yapılandırma yeniden yüklenir (Infrastructure).</summary>
public interface ISettingsStore
{
    /// <summary>Şu an geçerli değerler (varsayılanlar, appsettings ve kaydedilen ayarlar birleşmiş).</summary>
    EditableSettings Current();

    Task SaveAsync(EditableSettings settings, Guid? userId, CancellationToken cancellationToken);

    /// <summary>Tek bir yapılandırma bölümünü (ör. <c>MediaManager:Backup</c>) JSON olarak kaydeder ve yapılandırmayı yeniler.</summary>
    Task SaveSectionAsync(string section, object value, Guid? userId, CancellationToken cancellationToken);
}
