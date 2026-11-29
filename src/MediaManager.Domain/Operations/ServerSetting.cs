using MediaManager.Domain.Common;

namespace MediaManager.Domain.Operations;

/// <summary>
/// Bir ayar bölümünün (ör. <c>Playback</c>, <c>Transcoding</c>) JSON olarak saklanan değeri (Database-Design §3.7).
/// Uygulama başlarken gereken ayarlar (veri dizini, port, FFmpeg yolu) burada değil, appsettings'tedir.
/// </summary>
public sealed class ServerSetting
{
    public const int MaxKeyLength = 100;

    private ServerSetting()
    {
        Key = string.Empty;
        ValueJson = string.Empty;
    }

    public ServerSetting(string key, string valueJson, DateTime updatedAtUtc, Guid? updatedByUserId)
    {
        if (string.IsNullOrWhiteSpace(key) || key.Length > MaxKeyLength)
        {
            throw new DomainException($"Ayar anahtarı 1–{MaxKeyLength} karakter olmalıdır.");
        }

        Key = key;
        ValueJson = valueJson;
        UpdatedAt = updatedAtUtc;
        UpdatedByUserId = updatedByUserId;
    }

    public string Key { get; private set; }

    public string ValueJson { get; private set; }

    public DateTime UpdatedAt { get; private set; }

    public Guid? UpdatedByUserId { get; private set; }

    /// <summary>Optimistic concurrency token; her güncellemede artar.</summary>
    public int Version { get; private set; }

    public void Update(string valueJson, DateTime updatedAtUtc, Guid? updatedByUserId)
    {
        ValueJson = valueJson;
        UpdatedAt = updatedAtUtc;
        UpdatedByUserId = updatedByUserId;
        Version++;
    }
}
