using MediaManager.Application.Jobs;
using MediaManager.Application.Libraries;
using MediaManager.Domain.Libraries;
using MediaManager.Web.Resources;
using Microsoft.Extensions.Localization;

namespace MediaManager.Web.Localization;

/// <summary>Enum değerlerinin ve iş mesajlarının kullanıcının dilinde gösterimi (<see cref="EnumText"/>).</summary>
internal static class EnumDisplay
{
    /// <summary>Anahtar: <c>Tür.Değer</c> (ör. <c>LibraryKind.Movies</c>).</summary>
    public static string Key<TEnum>(TEnum value) where TEnum : struct, Enum => $"{typeof(TEnum).Name}.{value}";

    public static string Display<TEnum>(this IStringLocalizer<EnumText> localizer, TEnum value) where TEnum : struct, Enum =>
        localizer[Key(value)];

    /// <summary>Kütüphane hatası; sınır değerleri domain sabitlerinden gelir.</summary>
    public static string Display(this IStringLocalizer<EnumText> localizer, LibraryError error) => error switch
    {
        LibraryError.NameInvalid => localizer[Key(error), MediaLibrary.MaxNameLength],
        LibraryError.FolderPathTooLong => localizer[Key(error), LibraryFolder.MaxPathLength],
        _ => localizer[Key(error)],
    };

    /// <summary>Dile bağımsız iş mesajını biçimler (ADR-0031); kalıp <c>JobMessageKind.*</c> anahtarındadır.</summary>
    public static string Display(this IStringLocalizer<EnumText> localizer, JobMessage message) =>
        localizer[Key(message.Kind), message.Arguments.Cast<object>().ToArray()];
}
