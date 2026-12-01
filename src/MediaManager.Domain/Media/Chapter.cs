namespace MediaManager.Domain.Media;

/// <summary>
/// Video içindeki bölüm işareti (chapter; Database-Design §3). FFprobe ile okunur, dosya yeniden analiz edilince yenilenir;
/// oynatıcıda konum çubuğunda ve bölüm listesinde gösterilir (İB 7.1).
/// </summary>
public sealed class Chapter
{
    public const int MaxTitleLength = 200;

    private Chapter()
    {
    }

    /// <param name="start">Başlangıç zamanı (negatif olamaz).</param>
    /// <param name="title">Başlık; yoksa arayüz sıra numarasını gösterir.</param>
    public Chapter(TimeSpan start, string? title)
    {
        Id = Guid.CreateVersion7();
        StartTicks = Math.Max(0, start.Ticks);
        Title = string.IsNullOrWhiteSpace(title) ? null : Limit(title.Trim());
    }

    public Guid Id { get; private set; }

    public Guid MediaFileId { get; private set; }

    public long StartTicks { get; private set; }

    public string? Title { get; private set; }

    public TimeSpan Start => TimeSpan.FromTicks(StartTicks);

    private static string Limit(string value) => value.Length > MaxTitleLength ? value[..MaxTitleLength] : value;
}
