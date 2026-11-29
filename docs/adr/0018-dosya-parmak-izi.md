# ADR-0018: Taşınan dosya tespiti için parmak izi

- **Durum:** Kabul edildi · **Tarih:** 2026-11-29

## Karar
Parmak izi = dosya boyutu + XxHash64 (ilk 1 MB + son 1 MB), `System.IO.Hashing` paketiyle hesaplanır. Taramada "kayıp" bir dosya ile "yeni" bir dosya aynı kütüphanede aynı parmak izine sahipse `MediaFile` yeni konuma yeniden bağlanır; `MediaItem` ID'si ve kullanıcı verisi korunur.

## Alternatifler
- **Tam dosya hash'i:** Çok büyük video dosyalarında pahalı; reddedildi.
- **Yalnızca ad ve boyut:** Yeniden adlandırmada başarısız; reddedildi.

## Sonuçlar
Dosya başına yaklaşık 2 MB okuma. Parmak izi yalnızca yeni ve değişmiş dosyalar için hesaplanır.
