using MediaManager.Application.Notifications;
using MediaManager.Web.Resources;
using Microsoft.Extensions.Localization;

namespace MediaManager.Web.Components.Layout;

/// <summary>Bildirim metni: kaynak anahtarı okunduğu anda kullanıcının diliyle biçimlenir (Database-Design §3.7).</summary>
internal static class NotificationText
{
    public static string Message(IStringLocalizer<UiText> text, NotificationEntry entry)
    {
        try
        {
            var message = text[entry.MessageKey, entry.Args.Cast<object>().ToArray()];
            // Bilinmeyen anahtar (ör. eski sürümden kalan kayıt) anahtar adıyla değil genel metinle gösterilir.
            return message.ResourceNotFound ? text["Notifications.Generic"] : message.Value;
        }
        catch (FormatException)
        {
            // Kayıttaki argüman sayısı metindeki yer tutuculardan azsa.
            return text["Notifications.Generic"];
        }
    }
}
