# ADR-0010: Tarihler UTC DateTime olarak saklanır

- **Durum:** Kabul edildi · **Tarih:** 2026-11-29

## Bağlam
EF Core SQLite provider'ı `DateTimeOffset` sütunlarında sıralama ve karşılaştırmayı SQL'e çeviremez. EXIF çekim tarihi saat dilimi bilgisi içermez.

## Karar
- Sistem zamanları `DateTime` (`Kind = Utc`) olarak saklanır; okumada değer dönüştürücüsü `Utc` olarak işaretler. Zaman `IClock` üzerinden alınır.
- Fotoğraf ve video çekim zamanı (`DateTaken`, `PhotoMetadata.TakenAtLocal`) **yerel saat** olarak, dönüştürülmeden saklanır ve öyle gösterilir.
- Süreler `long` tick olarak saklanır.

## Sonuçlar
- Tarih karşılaştırmaları SQL'de çalışır.
- Arayüz UTC değerleri kullanıcının saat dilimine çevirerek gösterir.
