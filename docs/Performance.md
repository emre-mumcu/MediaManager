# Performans ölçümleri (İB 11.1)

Bu belge Risks.md §2.1 hedeflerinin nasıl ölçüldüğünü ve sonuçlarını kaydeder. Geliştiriciler ve sürüm kararını veren kişi içindir.

## Otomatik ölçüm

`tests/MediaManager.Web.Tests/Performance/ScalePerformanceTests.cs` hedef ölçekteki veritabanını üretir ve HTTP yanıt sürelerini ölçer. Test normal çalıştırmada atlanır, çünkü yaklaşık 3,5 dakika sürer.

```powershell
$env:MM_SCALE_TESTS = "1"
dotnet test tests/MediaManager.Web.Tests --filter-class "*ScalePerformanceTests" --output Detailed
```

Test şunları yapar:

- **Veri:** `ScaleSeed.Target` ile 10.000 film, 500 dizi (2.500 sezon, 50.000 bölüm), 100.000 fotoğraf ve 3.000 kişi üretir. Disk dosyası oluşturulmaz; bütün filmlere aynı önbellekteki kapak bağlanır.
- **Kullanıcılar:** 10 kullanıcı oluşturulur. Ölçüm, üç kütüphaneye de erişimi olan bir kullanıcıyla yapılır; erişim filtresi her sorguda çalışır.
- **Ölçüm:** Her uç için 3 ısınma isteğinden sonra 40 istek gönderilir ve p95 hesaplanır. Hedef aşılırsa test başarısız olur.

## Sonuçlar (2026-12-06)

Ölçüm geliştirme bilgisayarında, Debug derlemesiyle, `WebApplicationFactory` içinde ve sıcak önbellekle yapıldı. Release derlemesi daha hızlıdır.

| Metrik | Hedef | Ölçülen p95 |
|---|---|---|
| Ana sayfa (Static SSR) | < 300 ms | 141 ms |
| Film kütüphanesi, 1. sayfa (60 öğe) | < 300 ms | 63 ms |
| Film kütüphanesi, 100. sayfa | < 300 ms | 92 ms |
| Dizi kütüphanesi, 1. sayfa | < 300 ms | 95 ms |
| Fotoğraf zaman çizelgesi (100.000 kayıt) | < 300 ms | 10 ms |
| Arama, tam sözcük ("Gölge") | < 200 ms | 169 ms |
| Arama, yazarken ("Işı") | < 200 ms | 161 ms |
| Film ayrıntısı | < 300 ms | 4 ms |
| Görsel (önbellekte) | < 50 ms | 1 ms |
| Arama dizininin baştan kurulması (160.500 öğe) | < 2 dk | 57 sn |
| Sunucu belleği (çalışma kümesi, ölçüm sonunda) | < 1,5 GB | 251 MB |

### Giderilen darboğaz

İlk ölçümde arama p95 değeri 228 ms idi. Arama, sonuç kartlarını her içerik türü için ayrı bir sorguyla alıyordu. Her kart sorgusu kapak ve çevrimdışı durumu için ilişkili alt sorgular çalıştırıyordu. Şimdi bütün grupların kartları tek sorguyla alınıyor, ve kişi aramasında ad filtresi erişim denetiminden önce çalışıyor. Sonuç: 228 ms → 169 ms.

## Elle ölçülen metrikler

Aşağıdaki metrikler gerçek medya dosyası ve FFmpeg gerektirir. Otomatik testlerde ölçülmezler. Sürüm öncesinde FFmpeg kurulu makinede elle ölçülür ve sonuç bu tabloya yazılır.

| Metrik | Hedef | Nasıl ölçülür | Sonuç |
|---|---|---|---|
| Direct Play başlatma | < 2 sn | Tarayıcı geliştirici araçlarında "Oynat"a basıştan ilk karenin görünmesine kadar (H.264/AAC MP4) | Ölçülmedi |
| Transcode başlatma (NVENC, 1080p) | < 5 sn | HEVC/MKV bir dosyada "Oynat"tan ilk kareye; `/admin/streams` ekranında dönüştürme görünür | Ölçülmedi |
| Transcode içinde sarma | < 4 sn | Oynatma sırasında zaman çubuğunda ileri bir noktaya tıklayıp görüntünün gelmesine kadar | Ölçülmedi |
| 2 eşzamanlı 4K→1080p NVENC | ≥ 2× gerçek zaman | İki tarayıcıda 4K dosya oynatılır; log'daki FFmpeg `speed=` değeri | Ölçülmedi |
| 10 kullanıcı + 2 transcode altında bellek | < 1,5 GB | Yukarıdaki iki yayın sürerken 10 tarayıcı sekmesi farklı kullanıcılarla açık; Görev Yöneticisi'nde süreç belleği | Ölçülmedi (veritabanı yükünde 251 MB) |
| Değişmemiş kütüphanenin yeniden taranması (165.000 dosya) | < 3 dk | Tam taranmış bir kütüphanede `/admin/jobs` ekranından tarama süresi | Ölçülmedi |
