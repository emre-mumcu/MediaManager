namespace MediaManager.Domain.Media;

/// <summary>
/// Ekstra türü (Database-Design §3.2: <c>MediaItem.ExtraType</c>). Ekstralar ana listelerde gösterilmez; ait oldukları film veya
/// diziye bağlanır. Değerler veritabanında saklanacağı için değiştirilmez.
/// </summary>
public enum ExtraType
{
    Trailer = 1,
    BehindTheScenes = 2,
    Deleted = 3,
    Other = 9,
}
