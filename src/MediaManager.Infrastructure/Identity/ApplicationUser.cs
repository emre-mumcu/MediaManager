using MediaManager.Application.Users;
using Microsoft.AspNetCore.Identity;

namespace MediaManager.Infrastructure.Identity;

/// <summary>
/// Kullanıcı hesabı (Database-Design §3.1). ASP.NET Core Identity'ye bağlı olduğu için Infrastructure'dadır; Domain ve
/// Application bu tipe bağımlı değildir. Anahtar GUID v7'dir (ADR-0009).
/// </summary>
public sealed class ApplicationUser : IdentityUser<Guid>
{
    public const int MaxDisplayNameLength = AccountLimits.MaxDisplayNameLength;
    public const int MaxUserNameLength = AccountLimits.MaxUserNameLength;
    public const int MaxCultureLength = 10;
    public const int MaxLanguageLength = 3;
    public const string DefaultCulture = "tr-TR";

    public ApplicationUser()
    {
        Id = Guid.CreateVersion7();
        SecurityStamp = Guid.NewGuid().ToString("N");
    }

    public string DisplayName { get; set; } = string.Empty;

    /// <summary><c>Uploads\</c> altında göreli yol; profil görseli yoksa <see langword="null"/>.</summary>
    public string? AvatarPath { get; set; }

    public string PreferredCulture { get; set; } = DefaultCulture;

    /// <summary>ISO 639-2 (ör. <c>tur</c>).</summary>
    public string? PreferredAudioLanguage { get; set; }

    /// <summary>ISO 639-2; <c>none</c> altyazı kapalı demektir.</summary>
    public string? PreferredSubtitleLanguage { get; set; }

    /// <summary>Pasif kullanıcı giriş yapamaz ve açık oturumları geçersiz sayılır.</summary>
    public bool IsActive { get; set; } = true;

    /// <summary>Geçici parola (yönetici sıfırlaması, <c>reset-admin</c>) sonrası ilk girişte parola değişikliği zorunlu.</summary>
    public bool MustChangePassword { get; set; }

    /// <summary>Kullanıcıyı yöneten FamilyAdmin (Architecture §5.5).</summary>
    public Guid? ManagedByUserId { get; set; }

    /// <summary>Ebeveyn kontrolü: izin verilen en yüksek yaş sınırı; <see langword="null"/> sınırsız.</summary>
    public int? MaxContentRatingAge { get; set; }

    public bool HideUnratedContent { get; set; }

    public bool CanTranscode { get; set; } = true;

    /// <summary>kbps; <see langword="null"/> sınırsız.</summary>
    public int? MaxStreamingBitrate { get; set; }

    public DateTime CreatedAt { get; set; }

    public DateTime? LastLoginAt { get; set; }
}
