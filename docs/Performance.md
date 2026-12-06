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

## FFmpeg ve dosya sistemi ölçümleri (2026-12-06)

Bu ölçümler FFmpeg 9.0.2 (`D:\ffmpeg`) ve RTX 5070 (NVENC) ile, ayrı iki isteğe bağlı testle yapıldı. İkisi de `MM_SCALE_TESTS=1` ister:

- `tests/MediaManager.Infrastructure.Tests/Performance/TranscodePerformanceTests.cs`: Uygulamanın kendi `HlsSessionManager`'ını ve FFmpeg argümanlarını kullanır. Girdiler sentetiktir: 1080p ve 4K HEVC 10-bit, 5.1 AAC. Bir kez üretilir ve `%TEMP%\mm-perf-media` altında saklanır.
- `tests/MediaManager.Web.Tests/Performance/RescanPerformanceTests.cs`: Diskte hedef ölçekte bir dosya ağacı kurar (`%TEMP%\mm-perf-tree`). İlk taramadan sonra ikinci, değişmemiş taramayı ölçer.

```powershell
$env:MM_SCALE_TESTS = "1"; $env:PATH = "D:\ffmpeg;$env:PATH"
dotnet test tests/MediaManager.Infrastructure.Tests --filter-class "*TranscodePerformanceTests" --output Detailed
dotnet test tests/MediaManager.Web.Tests --filter-class "*RescanPerformanceTests" --output Detailed
```

| Metrik | Hedef | Ölçülen | Not |
|---|---|---|---|
| Transcode başlatma (HEVC 10-bit 1080p → H.264, NVENC) | < 5 sn | 1,03 sn (en kötü, 5 deneme; ortanca 0,83) | İstekten ilk 6 sn'lik segmentin hazır olmasına kadar. Tarayıcının ilk kareyi çizmesi buna birkaç yüz ms ekler |
| Transcode içinde sarma | < 4 sn | 1,04 sn (en kötü, 5 konum) | Oynatıcının yaptığı gibi oturum yeni konumla değiştirilir |
| 2 eşzamanlı 4K→1080p NVENC | ≥ 2× | 3,3× ve 3,3× | 20 sn pencerede üretilen medya süresi / gerçek süre. Tek oturumda 4,8× |
| Bellek, 2 dönüştürme | < 1,5 GB | ~1,45 GB: uygulama ~250 MB + FFmpeg 2 süreç toplam 1.193 MB | FFmpeg dahil; aşağıdaki nota bakın |
| Değişmemiş yeniden tarama (hedef ölçek) | < 3 dk | 10,6 sn | 160.000 dosya: 10.000 film, 50.000 bölüm, 100.000 fotoğraf (dizi ve sezon klasörleriyle ~165.000 öğe); 0 değişiklik algılandı |

**Bellek notu.** 4K→1080p dönüştüren her FFmpeg süreci başta ~800 MB tutuyordu (iki dönüştürmede toplam 1.600 MB). Bunun büyük kısmı CUDA bağlamı ve GPU'dan inen 4K karelerdir. FFmpeg varsayılan olarak her işlemci çekirdeği için tamponlu iş parçacığı açar. Kullanıcı kararıyla (Seçenek 2, 2026-12-06) dönüştürmede çözücü ve filtre iş parçacıkları 4 ile sınırlandı (`-threads 4 -filter_threads 4`, `HlsSessionManager.TranscodeThreads`). Sonuç: iki dönüştürmede FFmpeg toplamı 1.193 MB; başlatma, sarma ve hız değişmedi. Böylece bellek hedefi FFmpeg dahil karşılanır. Ölçeklemeyi GPU'ya taşımak (`scale_cuda`, tek süreçte 654 MB) daha az kazanç ve daha fazla risk getirdiği için uygulanmadı. GPU'suz makinedeki yazılım kodlama yolu (libx264) bu sınırla ölçülmedi; kodlayıcının kendi iş parçacıkları sınırlanmadığı için etkinin küçük olması beklenir.

## Elle ölçülecek metrik

| Metrik | Hedef | Nasıl ölçülür | Sonuç |
|---|---|---|---|
| Direct Play başlatma | < 2 sn | Tarayıcı geliştirici araçlarında "Oynat"a basıştan ilk karenin görünmesine kadar (H.264/AAC MP4). Sunucu tarafı yalnızca dosyanın aralıklı (Range) gönderimidir; süreyi tarayıcı belirler | Bekliyor |

**İlk tarama notu.** Aynı ağacın ilk taraması (160.000 yeni dosya, kayıt oluşturma) 943 sn (~16 dk) sürdü. İçerik analizi ve kapak üretimi bunun dışındadır; arka plan işleri olarak sonra çalışır. Bu metrik için hedef tanımlanmamıştır. İlk kurulumda büyük kütüphanelerin görünmesi bu kadar sürebilir; kullanıcı rehberinde belirtilmiştir.
