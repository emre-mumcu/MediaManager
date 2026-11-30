namespace MediaManager.Domain.Media;

/// <summary>
/// Yaş sınırı (Database-Design §3.5). Ebeveyn kontrolü öğenin veya kütüphanenin yaş sınırını kullanıcının izin verilen
/// en yüksek yaşıyla karşılaştırır. Kod ("7+") evrenseldir ve arayüzde doğrudan gösterilir.
/// </summary>
public sealed class ContentRating
{
    public const int MaxCodeLength = 10;

    private ContentRating()
    {
        Code = string.Empty;
    }

    public ContentRating(Guid id, string code, int minAge, int sortOrder)
    {
        Id = id;
        Code = code;
        MinAge = minAge;
        SortOrder = sortOrder;
    }

    public Guid Id { get; private set; }

    public string Code { get; private set; }

    /// <summary>İzlemek için gereken en düşük yaş (Genel İzleyici: 0).</summary>
    public int MinAge { get; private set; }

    public int SortOrder { get; private set; }
}
