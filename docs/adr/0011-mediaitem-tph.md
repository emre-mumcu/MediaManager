# ADR-0011: MediaItem için tek TPH hiyerarşisi

- **Durum:** Kabul edildi · **Tarih:** 2026-11-29

## Karar
Movie, Series, Season, Episode, Video ve Photo tek `MediaItem` tablosunda tutulur (`Kind` discriminator). Fotoğrafa özel EXIF alanları 1:1 `PhotoMetadata` tablosundadır. Teknik dosya bilgileri `MediaFile` ve `MediaStream` tablolarındadır.

## Gerekçe
Favoriler, izleme listesi, erişim kontrolü, arama, koleksiyonlar ve fotoğraf/video karışık zaman çizelgesi tek bir FK ve tek sorgu ile çalışır.

## Alternatifler
- **TPT:** Her sorguda join gerekir; reddedildi.
- **Photo için ayrı tablo:** Favoriler ve erişim için çift tablo ve UNION sorgular gerektirir; reddedildi.

## Sonuçlar
- Türe özgü kurallar (ör. Episode'un Season altında olması) Domain'de zorlanır.
- Ana tabloda türlerin bir kısmı için boş kalan sütunlar bulunur (kabul edildi).
