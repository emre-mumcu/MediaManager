# Medya İşleme

> Bu belge, sunucuyu kuran kullanıcı ve projeye katkı veren geliştirici içindir. Tarama sonrasında dosyalara ne yapıldığını
> anlatır: teknik bilgi okuma (probe), metadata, kapak ve arka plan görselleri (P0 §6). Ayrıntılı tasarım
> [Architecture.md](Architecture.md) §6.3–6.5'tedir. İB 6.8 itibarıyla günceldir. Fotoğraf hattı Phase 8'de eklenecek.

Uygulama tamamen çevrimdışıdır: hiçbir bilgi veya görsel internetten alınmaz (ADR-0003). Medya klasörlerine hiçbir şey yazılmaz;
üretilen her şey önbellek (`Cache`) veya yükleme (`Uploads`) dizinindedir.

## İşlem sırası

Her tarama (elle, zamanlanmış veya klasör değişikliğiyle) şu zinciri kuyruğa alır:

1. **Tarama:** yeni, değişmiş, taşınmış ve kayıp dosyalar bulunur ([Media-Naming.md](Media-Naming.md#tarama-nasıl-çalışır)).
2. **Probe:** yeni ve değişmiş dosyaların süresi, kapsayıcısı, akışları (video, ses, altyazı, HDR biçimi) ve bölüm işaretleri (chapter) FFmpeg'in `ffprobe`
   aracıyla okunur. Değişmemiş dosyalar yeniden okunmaz.
3. **Yerel metadata:** NFO, gömülü etiketler ve dosya adı birleştirilir (aşağıda).
4. **Görseller:** poster, arka plan ve küçük görsel üretilir (aşağıda).

Uzun işler HTTP isteği içinde değil, arka plan kuyruğunda çalışır; ilerleme kütüphane sayfasındaki "Son işler" listesinde görünür.

## FFmpeg

FFmpeg uygulamayla dağıtılmaz ve indirilmez. Yolu `MediaManager:FFmpeg:Directory` ayarından okunur (ör. `C:\FFmpeg\bin`).
FFmpeg yoksa tarama yine çalışır, fakat süre/akış bilgisi ve videodan kare alınamaz.

## Metadata önceliği

Her alan için ilk dolu kaynak kullanılır (ADR-0033):

1. **Kullanıcının düzenlediği ve kilitli alan.** Düzenleme sayfasında değiştirilen alan otomatik kilitlenir; yeniden taramada
   ezilmez. Kilit kaldırılırsa alan yerel kaynağına döner.
2. **NFO** (`movie.nfo`, `<video adı>.nfo`, `tvshow.nfo`, `season.nfo`, bölüm NFO'su).
3. **Gömülü etiketler** (başlık, açıklama, yıl, tür). Gömülü başlık yalnızca "temiz" görünüyorsa dosya adının önüne geçer
   (sürüm adı, kodek veya yayın grubu içermiyorsa).
4. **Dosya ve klasör adı.**

Dil ISO 639-2 (`tur`), ülke ISO 3166 (`TR`) kodu olarak saklanır. Yaş sınırı yalnızca elle verilir (öğe veya kütüphane
varsayılanı); NFO'daki derecelendirme şimdilik okunmaz.

## Görseller

Her film, bölüm, dizi ve sezon için üç görsel üretilir:

| Görsel | Boyut | Kullanım |
|---|---|---|
| `poster.webp` | 600 px genişlik, 2:3 | Kartlar, ayrıntı sayfası |
| `backdrop.webp` | 1920 px genişlik, 16:9 | Ayrıntı sayfası arka planı |
| `thumb.webp` | 400 px genişlik, 16:9 | Bölüm kartları, "Devam Et" |

### Kaynak önceliği

Görsel türü başına ilk uygun kaynak kullanılır:

1. **Kullanıcının seçtiği kare veya yüklediği görsel.** Otomatik üretim bunlara dokunmaz.
2. **Klasördeki yerel görsel** (`poster.jpg`, `fanart.jpg`, `<video adı>-poster.jpg` vb.;
   [Media-Naming.md](Media-Naming.md#yerel-görseller-ve-nfo)). Dosya değişince görsel yeniden üretilir; silinince kareye dönülür.
3. **Gömülü kapak** (MKV/MP4 içindeki kapak resmi), yalnızca poster için.
4. **Video karesi.**

Yerel görsel ve yüklenen görsel en fazla 20 MB ve 50 megapiksel olabilir; daha büyük veya okunamayan dosya yok sayılır.

### Kare seçimi

- Başlangıç noktası videonun 1. dakikasıdır (`MediaManager:Artwork:FrameSeconds`); 2 dakikadan kısa videolarda sürenin %10'u.
- Aday noktalar: başlangıç, +15 sn, +30 sn, +60 sn, sürenin %25'i ve %50'si. Her noktada 50 karelik pencerenin en temsilî
  karesi alınır.
- Siyah (ortalama parlaklık < 20) veya tek renk (parlaklık sapması < 6) kareler reddedilir; hiçbir aday uygun değilse başlangıç
  karesi kullanılır.
- **HDR** (HDR10, HLG, Dolby Vision) videolarda kare tone mapping ile SDR'ye çevrilir; renkler soluk görünmez.
- Dizi ve sezon görselinde klasörde yerel görsel yoksa ilk bölümün karesi kullanılır.

### Elle değiştirme

İçerik veya dizi sayfasındaki **Kapaklar** düğmesi (metadata düzenleme yetkisi olanlar):

- **Kare seç:** kaydırıcıyla zaman seçilir, önizleme anında güncellenir; onaylanan kare üç görseli de değiştirir.
- **Görsel yükle:** JPEG, PNG veya WebP. Poster yalnızca posteri, arka plan hem arka planı hem küçük görseli değiştirir.
  Yüklenen dosya WebP'ye yeniden kodlanır.
- **Otomatiğe dön:** elle seçilen görseller silinir ve otomatik üretim yeniden çalışır.

## Önbellek

- Görseller `Cache\artwork\` altındadır; tarayıcıya uzun süreli önbellek başlığıyla ve sürüm numaralı adresle sunulur.
- Önbellek silinirse görseller bir sonraki taramada yeniden üretilir. Yüklenen görseller `Uploads\artwork\` altında olduğu için
  önbellek temizliğinden etkilenmez.

## Ölçek testi verisi

`tests/MediaManager.Testing/ScaleSeed.cs` veritabanını dosya gerektirmeden hedef ölçekte (10.000 film, 500 dizide 50.000 bölüm)
sentetik kayıtlarla doldurur (Risks P12). Ölçüm testi isteğe bağlıdır:

```powershell
$env:MM_SCALE_TESTS = "1"
dotnet test --project tests/MediaManager.Application.Tests --filter-method "*Target_scale_queries_are_measured" --output Detailed
```
