# Oynatma ve Dönüştürme

> Bu belge sunucuyu kuran ve yöneten kullanıcı içindir. Bir videonun tarayıcıda nasıl oynatıldığını, ne zaman dönüştürüldüğünü
> ve bunun nasıl ayarlanacağını anlatır (P0 §7). Teknik tasarım: [Architecture.md](Architecture.md) §6.7, ADR-0006, ADR-0019.
> Phase 7 (İB 7.1–7.8) itibarıyla günceldir.

## Üç oynatma yolu

Oynatıcı açılınca tarayıcı hangi biçimleri oynatabildiğini bildirir; sunucu her dosya için yolu seçer ve gerekçesini kaydeder.

| Yol | Ne zaman | Sunucu yükü |
|---|---|---|
| **Doğrudan oynatma** | Dosya biçimi, video ve ses tarayıcıda oynatılabiliyor (ör. MP4 + H.264 + AAC) | Yok; dosya olduğu gibi gönderilir |
| **Doğrudan akış** | Video oynatılabiliyor ama dosya biçimi (MKV) veya ses (AC-3, DTS) değil; ya da varsayılan olmayan ses parçası seçildi | Düşük; video kopyalanır, gerekirse ses AAC'ye çevrilir |
| **Dönüştürme** | Video oynatılamıyor (ör. HEVC 10 bit, tarayıcıya göre), bit hızı sınırı aşılıyor, daha düşük kalite seçildi veya görüntü tabanlı altyazı (PGS) seçildi | Yüksek; video H.264'e yeniden kodlanır |

Doğrudan akış ve dönüştürme HLS ile yapılır (6 saniyelik parçalar). Oturum geçici dizinde (`Transcoding\`) tutulur; oynatıcı
kapanınca veya 60 saniye sinyal gelmezse FFmpeg durdurulur ve dizin silinir. Sunucu çökerse FFmpeg süreçleri de kapanır.

## Kalite

Oynatıcının ayarlar panelinde **Kalite** seçilebilir: Otomatik, 1080p (10 Mbps), 720p (4 Mbps), 480p (1,5 Mbps).

- **Otomatik:** dosya doğrudan oynatılabiliyorsa öyle; dönüştürülmesi gerekiyorsa kaynak çözünürlüğünde.
- Daha düşük bir kalite seçilirse dosya doğrudan oynatılabilse bile o kalitede dönüştürülür (yavaş ağ için).
- Hesabın bit hızı sınırı varsa kalite bu sınırı aşamaz.

## Hesap ayarları

**Yönetim › Kullanıcılar › (kullanıcı)** sayfasında, "Akış" bölümünde:

- **Dönüştürmeye izin ver:** kapalıysa tarayıcının oynatamadığı videolar dönüştürülmez (doğrudan akış yine çalışır). Bu durumda
  oynatıcı "Bu dosya bu tarayıcıda veya bu hesapla oynatılamıyor" der.
- **Akış bit hızı sınırı:** Sınırsız, 20, 10, 4 veya 1,5 Mbps. Sınırı aşan dosyalar sınıra uygun kalitede dönüştürülür.

## Sunucu ayarları (`appsettings.json`, `MediaManager:Streaming`)

| Ayar | Varsayılan | Açıklama |
|---|---|---|
| `Encoder` | `auto` | `auto`: NVIDIA ekran kartı (NVENC) varsa onu, yoksa işlemciyi (libx264) kullanır. `nvenc` veya `libx264` ile zorlanabilir |
| `MaxTranscodes` | 2 | Aynı anda en fazla dönüştürme; dolunca yeni istekler "Sunucu şu anda meşgul" görür |
| `MaxSessions` | 6 | Aynı anda en fazla doğrudan akış + dönüştürme |
| `MaxSessionsPerUser` | 2 | Kullanıcı başına; aşılırsa en eski oturum kapanır |
| `MinimumFreeDiskGigabytes` | 5 | `Transcoding\` dizininin bulunduğu diskte gereken en az boş alan |
| `SegmentSeconds` | 6 | HLS parça süresi |
| `SessionTimeoutSeconds` | 60 | Sinyal gelmeyen oturumun kapanma süresi |

Geçici dizin `MediaManager:Storage:TranscodingDirectory` ile ayrı (hızlı) bir diske taşınabilir.

## NVENC (ekran kartıyla dönüştürme)

- NVENC, sunucu başlarken tek karelik bir sınamayla denetlenir; sonuç `/health` sayfasında ve günlükte ("NVENC kullanılabilir")
  görünür.
- NVENC kullanılamıyorsa (ör. sürücü eski: en az 610.00 gerekir) dönüştürme işlemciyle yapılır; bir oturumda NVENC başlamazsa o oturum
  kendiliğinden libx264 ile yeniden dener.
- İşlemciyle 4K dönüştürme gerçek zamandan yavaş olabilir; 4K kaynakları için NVENC önerilir.

## Altyazılar ve ses

- Metin altyazıları (SRT, ASS/SSA, WebVTT, MP4 içi) tarayıcıda gösterilir; ilk seçimde WebVTT'ye çevrilip önbelleğe alınır. ASS/SSA
  biçimlendirmesi düz metne indirgenir. UTF-8 olmayan Türkçe dosyalar Windows-1254 kabul edilir (`MediaManager:Subtitles:FallbackEncoding`).
- Görüntü tabanlı altyazılar (PGS, VobSub) yalnızca videoya gömülerek gösterilebilir; seçilince video dönüştürülür.
- Altyazı zamanı oynatıcıda ±10 saniye kaydırılabilir.
- Ses parçası oynatıcıdan seçilir; son seçilen ses ve altyazı dili tarayıcıda hatırlanır.

## Aktif yayınlar

**Kullanıcı menüsü › Aktif yayınlar** (SuperAdmin ve Admin): son 60 saniyede oynatılan içerikler, kim izliyor, hangi yolla ve neden
(kararın gerekçeleri), video nasıl işleniyor (dosyanın kendisi, kopyalama, NVENC veya libx264).

## Bilinen sınırlar (v1)

- HDR (HDR10, HLG, Dolby Vision) videolar dönüştürülürken renkler SDR'ye eşlenmez; soluk görünebilir. HDR ekranlı ve HEVC destekli
  tarayıcıda doğrudan oynatma veya doğrudan akış renkleri korur.
- Ses dönüştürme stereo AAC'dir (5.1 korunmaz).
- Görüntü tabanlı altyazı gömme gerçek PGS dosyasıyla henüz denenmedi.
- Otomatik intro algılama yoktur; intro/outro elle işaretlenir (oynatıcının ayarlar paneli, düzenleme yetkisi olanlar).

## Sorun giderme

| Belirti | Olası neden |
|---|---|
| "Bu dosya bu tarayıcıda veya bu hesapla oynatılamıyor" | Hesapta dönüştürme kapalı, FFmpeg bulunamıyor veya tarayıcı HLS desteklemiyor |
| "Sunucu şu anda meşgul" | `MaxTranscodes` veya `MaxSessions` dolu |
| "Sunucunun geçici diskinde yeterli boş alan yok" | `Transcoding\` diskinde `MinimumFreeDiskGigabytes`'tan az alan |
| Dönüştürme takılıyor | NVENC yoksa ve kaynak 4K ise işlemci yetişemiyor; kaliteyi düşürün |
| Neden dönüştürüldüğü merak ediliyor | Aktif yayınlar sayfası veya günlükteki "Oynatma kararı" satırı |
