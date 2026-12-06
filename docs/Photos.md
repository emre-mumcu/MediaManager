# Fotoğraf galerisi

Phase 8 (P0 §6A, ADR-0020). Kullanıcı ve yönetici için kısa başvuru.

## Kütüphane

- **Fotoğraflar** türünde kütüphane oluşturun, bir veya daha çok klasör ekleyin. Albüm = klasördür; uygulama klasörlere hiçbir şey yazmaz.
- Desteklenen biçimler: JPEG, PNG, WebP, GIF (ilk kare küçük resim, görüntüleyicide animasyon). **HEIC/HEIF, AVIF ve RAW** (DNG, CR2/CR3, NEF, ARW, ORF, RW2, RAF, SRW, PEF) listelenir ama önizlemesi üretilmez; "Desteklenmeyen biçim" olarak görünür ve orijinali indirilebilir.
- Klasördeki videolar (mp4, mov …) galeride video olarak görünür ve oynatıcıda açılır (normal analiz ve kapak hattı).
- Gizli klasörler (`.xxx`), `@eaDir`, `#recycle` gibi NAS/sistem klasörleri taranmaz.

## İşleme hattı

1. **Tarama:** her fotoğraf için `Photo` öğesi; zaman çizelgesi tarihi önce dosya değişiklik zamanıdır.
2. **Fotoğraf işleme** (`PhotoExifBatch` işi, tarama sonrası otomatik): EXIF okunur (çekim zamanı, kamera, objektif, pozlama, ISO, yön, GPS), çekim zamanı varsa zaman çizelgesi tarihi düzeltilir; 400 px kısa kenarlı ızgara görseli üretilir (`Cache\photos\…\grid.webp`).
3. **Ekran görseli** (2048 px uzun kenar) fotoğraf ilk açıldığında üretilir ve önbelleğe alınır (`view.webp`); kaynak değişirse yeniden üretilir.

- EXIF yönü (1–8) bütün görsellerde uygulanır. Büyük JPEG'ler küçültülerek çözülür (100 MP'de bellek artışı < 500 MB, testli).
- GPS koordinatı saklanır, **gösterilmez** (harita servisi internet gerektirir).
- Dosya değişirse yeniden işlenir; bozuk dosya işin geri kalanını durdurmaz (dosyada hata notu kalır).

## Arayüz

- **Zaman çizelgesi** (`/photos/{kütüphane}`): aylara göre gruplu, yapışkan ay başlıkları; sayfalar "Daha eski" bağlantısıyla (keyset, 240 öğe). İlk sayfada **Bu gün geçmişte** şeridi.
- **Albümler** (`/photos/{kütüphane}/albums`): klasör ağacı, kapak = klasördeki ilk fotoğraf.
- **Görüntüleyici:** ← / → önceki/sonraki, Esc kapat, I bilgiler, S slayt gösterisi (5 sn), Z / çift tık / tekerlek yakınlaştır, yakınken sürükle; dokunmatikte yatay kaydır = önceki/sonraki, aşağı kaydır = kapat. "Orijinali indir" dosyanın kendisini verir.
- Erişim ve ebeveyn kuralları videolarla aynıdır (kütüphane erişimi, kütüphane/öğe yaş sınırı).

## Bilinen sınırlar (v1)

- Sanal (elle oluşturulan) albüm yok (ADR-0020 güncellemesi).
- HEIC/RAW önizlemesi yok; harita yok; yüz tanıma yok.
- Albüm sayfası bir klasörde en fazla 3000 öğe gösterir.
