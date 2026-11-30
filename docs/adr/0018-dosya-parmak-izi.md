# ADR-0018: Taşınan dosya tespiti için parmak izi

- **Durum:** Kabul edildi · **Tarih:** 2026-11-29

## Karar
Parmak izi = dosya boyutu + XxHash64 (ilk 1 MB + son 1 MB), `System.IO.Hashing` paketiyle hesaplanır. Taramada "kayıp" bir dosya ile "yeni" bir dosya aynı kütüphanede aynı parmak izine sahipse `MediaFile` yeni konuma yeniden bağlanır; `MediaItem` ID'si ve kullanıcı verisi korunur.

## Alternatifler
- **Tam dosya hash'i:** Çok büyük video dosyalarında pahalı; reddedildi.
- **Yalnızca ad ve boyut:** Yeniden adlandırmada başarısız; reddedildi.

## Sonuçlar
Dosya başına yaklaşık 2 MB okuma. Parmak izi yalnızca yeni ve değişmiş dosyalar için hesaplanır.

## Uygulama notu (İB 6.3a, 2026-11-30)
- Okuma: boyut (8 bayt, little-endian) + ilk 1 MB + son 1 MB (dosya 2 MB'tan küçükse örtüşme olmadan kalan kısım); sonuç 16 karakter onaltılık. Dosya `FileShare.ReadWrite | Delete` ile yalnızca okunur; okunamazsa parmak izi boş kalır ve "okunamayan dosya" tarama sorunu yazılır.
- Adaylar: aynı kütüphanede `Missing` durumundaki dosyalar (bu taramada kaybolanlar ve önceki taramalardan beri kayıp olanlar). Kütüphane klasörleri arasında taşınma da tanınır; kütüphaneler arası taşınma tanınmaz.
- 6.3 öncesinde eklenmiş, parmak izi olmayan dosyalar için parmak izi ilk taramada bir kez hesaplanır; sonrasında yalnızca yeni ve değişen dosyalar okunur.
