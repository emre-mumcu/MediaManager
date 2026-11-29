# ADR-0012: Kullanıcı–öğe durumu tek tabloda

- **Durum:** Kabul edildi · **Tarih:** 2026-11-29

## Karar
İzleme ilerlemesi, izlendi bilgisi, oynatma sayısı, favori ve izleme listesi `UserItemData (UserId, MediaItemId)` tablosundadır. İzleme geçmişi ayrıca `PlaybackSession` tablosunda tutulur.

## Gerekçe
Liste ekranları her kart için bütün bu bilgilere ihtiyaç duyar; tek join ile gelir. Kısmi (filtered) index'ler "Devam Et", favoriler ve izleme listesini hızlandırır.

## Sonuçlar
P0'daki ayrı UserPlaybackProgress, UserFavorite ve UserWatchlist tabloları bu tabloda birleştirilmiştir.
