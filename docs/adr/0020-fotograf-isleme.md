# ADR-0020: Fotoğraf işleme — SkiaSharp + MetadataExtractor

- **Durum:** Kabul edildi · **Tarih:** 2026-11-29

## Karar
- Thumbnail ve önizleme üretimi, yön düzeltme (EXIF orientation) ve video karelerinin boyutlandırılıp kırpılması **SkiaSharp** (MIT) ile süreç içinde yapılır. Çıktı formatı WebP.
- EXIF okuma **MetadataExtractor** (Apache-2.0) ile yapılır.
- Video karesinin kendisi FFmpeg ile çıkarılır.

## Alternatifler
- **FFmpeg ile fotoğraf thumbnail'i:** Her fotoğraf için ayrı süreç başlatmak gerekir; 100.000 fotoğrafta yavaş. Reddedildi.
- **ImageSharp:** Split license; reddedildi.

## Sonuçlar
SkiaSharp native DLL'leri yayına dahil edilir (single-file publish kullanılmaz). HEIC/RAW desteklenmez.

## Güncelleme (Phase 8, 2026-12-02, kullanıcı kararı)
- **`view` görseli (2048 px) ilk açılışta üretilir** ve önbelleğe alınır; arka planda yalnızca `grid` (400 px) üretilir. Gerekçe: 100.000 fotoğrafta `view` görselleri 30–50 GB önbellek tutar; önbellek yalnızca bakılan fotoğraflarla büyür. İlk açılış bir kerelik ~0,2–0,5 sn.
- Sanal (elle oluşturulan) albümler v1'de yok: albüm = klasör (P0 §6A), artı tarih zaman çizelgesi.
