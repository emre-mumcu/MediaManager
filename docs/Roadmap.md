# MediaManager — Yol Haritası ve Kabul Kriterleri

- **Durum:** Onaylandı (Tur 3, 2026-11-29)
- **Tarih:** 2026-11-29
- **Kapsam:** P0 §21 Tur 3, madde 15–16. Mimari: [Architecture.md](Architecture.md) · Riskler: [Risks.md](Risks.md)

---

## 1. Çalışma düzeni

- Her faz **iş birimlerine** (İB) bölünür. Her iş birimi kendi başına derlenen, test edilen ve **tek commit** olan bir değişikliktir.
- İş birimi döngüsü:
  1. İlgili dokümanları ve mevcut kodu incele.
  2. Kısa plan + açık sorular.
  3. Kod + testler.
  4. `dotnet build` (0 uyarı) + `dotnet test`.
  5. Rapor ve commit mesajı önerisi.
  6. Onay gelince commit + `docs/Status.md` güncellemesi.
- **Faz sonu:** Kabul kriterlerinin tek tek kontrolü ve raporlanması, faz onayı, ardından bir sonraki faz.
- Her iş birimi için genel "tamamlandı" tanımı CLAUDE.md §8'dir. Aşağıdaki kabul kriterleri buna **ek** olarak fazın bütününe uygulanır.
- Büyüklük tahmini: **K** (küçük, tek oturum), **O** (orta, 1–2 oturum), **B** (büyük, 2+ oturum).

```
Phase 1 ✔ ─► 2 Foundation ─► 3 Walking Skeleton ─► 4 UI Foundation ─► 5 Identity & Security
                                                                              │
     11 Quality & Release ◄─ 10 Administration ◄─ 9 Advanced ◄─ 8 Photos ◄─ 7 Playback ◄─ 6 Media Mgmt
```

**Kilometre taşları**

| KT | Faz sonu | Ne kullanılabilir hale gelir? |
|---|---|---|
| KT1 | Phase 3 | Bu bilgisayarda bir klasördeki filmler taranır, kapak üretilir ve tarayıcıda oynatılır |
| KT2 | Phase 5 | Aile üyeleri yerel ağdan güvenli şekilde (HTTPS, 2FA) giriş yapabilir |
| KT3 | Phase 7 | Diziler ve filmler her formatta oynatılır (transcoding dahil). **İlk gerçek kullanım** |
| KT4 | Phase 8 | Fotoğraf galerisi |
| KT5 | Phase 11 | Windows Service olarak kurulan v1.0 |

---

## 2. Fazlar

### Phase 2 — Foundation

| İB | İçerik | Büyüklük |
|---|---|:-:|
| 2.1 | Solution iskeleti: `global.json`, `Directory.Build.props` (net11.0, Nullable, TreatWarningsAsErrors), `Directory.Packages.props`, `.editorconfig`, **`.gitattributes`** (satır sonu normalizasyonu), `MediaManager.slnx`, 4 src + 5 test projesi, proje referansları, `packages.lock.json` | K |
| 2.2 | Hosting: `DataDirectories` (Dev: `C:\ProgramData\MediaManager-Dev`), yapılandırma (`appsettings.json` + `appsettings.Local.json`), Serilog (dosya, rotasyon, hassas veri maskeleme), CorrelationId | O |
| 2.3 | `PortSelector` (11977 → 12977 → … 19977, sabitleme), yalnızca loopback dinleme, `LocalNetworkOnlyMiddleware` (IPv4/IPv6, aynı önek kuralı) | O |
| 2.4 | Persistence: `MediaDbContext`, `IMediaDbContext`, bağlantı interceptor'ı (pragma'lar, `MM_TR` collation), UTC dönüştürücü, GUID v7, `IDbWriteGate`, `IClock`. İlk migration (yalnızca System tabloları: ServerSetting, BackgroundJob, AuditLog). Migration öncesi otomatik yedek | O |
| 2.5 | Data Protection (anahtar dizini + DPAPI). FFmpeg: `FfmpegLocator`, sürüm okuma, NVENC tespiti, `ProcessRunner` + Windows Job Object. Health checks (veritabanı, FFmpeg, NVENC, disk) ve basit bir `/health` sayfası | O |
| 2.6 | `MediaManager.Testing`: sentetik medya üretici (FFmpeg lavfi: renk deseni + ton, farklı codec/container/altyazı, siyah kare segmenti), geçici SQLite fixture (İB 2.4'te eklendi). `WebApplicationFactory` tabanı (yalnızca Web.Tests kullandığı için `MediaManager.Web.Tests/Infrastructure` içinde). `docs/Third-Party-Licenses.md`, `docs/Development-Guide.md` (ilk sürüm) | O |

**Kabul kriterleri**

- [ ] `dotnet build` uyarısız; `dotnet test` başarılı.
- [ ] Uygulama `dotnet run` ile `http://127.0.0.1:11977` adresinde açılır. Port doluyken 12977'ye geçtiği test ile doğrulanmıştır. Sabit port doluyken açık bir hata verir.
- [ ] Uygulama yalnızca loopback adreslerini dinler (S19).
- [ ] `LocalNetworkOnlyMiddleware` test matrisi geçer (özel/genel IPv4, IPv4-mapped, ULA, link-local, aynı/farklı önekli global IPv6).
- [ ] Veritabanı `C:\ProgramData\MediaManager-Dev\Data` altında WAL modunda oluşur. `MM_TR` collation Türkçe sıralama testini (ı/i/İ/I, ş, ğ) geçer.
- [ ] Bekleyen migration varken otomatik yedek alınır.
- [ ] `/health` sayfası FFmpeg 9.0.2'yi ve NVENC'i "kullanılabilir" olarak gösterir. FFmpeg bulunamadığında "kullanılamıyor" görünür ve uygulama yine açılır.
- [ ] Job Object testi: üst süreç sonlandırıldığında alt FFmpeg süreci de sonlanır.
- [ ] Sentetik medya üretici en az 5 farklı dosya profili üretir. FFmpeg yoksa ilgili testler atlanır.
- [ ] Log dosyasında hassas veri maskeleme testi geçer (S14).

### Phase 3 — Walking Skeleton (KT1)

| İB | İçerik | Büyüklük |
|---|---|:-:|
| 3.1 | Domain ve migration: MediaLibrary, LibraryFolder, MediaItem (Movie, Video), MediaFile, MediaStream, Artwork, UserItemData | O |
| 3.2 | Basit film adı ayrıştırıcı (`Ad (Yıl)`), tek klasör tarama işi (Channels + BackgroundJob), `SafePathResolver`, FFprobe istemcisi | O |
| 3.3 | Kapak üretimi: `FrameSelectionPolicy` (1. dakika / %10, siyah kare atlama), `FrameExtractor`, SkiaSharp ile poster, backdrop ve thumb üretimi, `/api/img` endpoint'i (ETag) | O |
| 3.4 | Minimal arayüz (düz Bootstrap): kütüphane ve klasör ekleme formu, film listesi, detay sayfası. `/api/stream` (Range) ve düz `<video>` oynatma | O |
| 3.5 | `WatchProgressPolicy` (%5/%90, yapılandırılabilir), `/api/progress`, "Devam Et" şeridi, kaldığı yerden devam | K |

**Kabul kriterleri**

- [ ] `TestVideo/` klasörü kütüphane olarak eklenip tarandığında bütün videolar listelenir.
- [ ] Her video için 1. dakikadan (kısa videolarda %10'dan) kapak üretilir. Siyah kare içeren sentetik testte siyah kare seçilmez.
- [ ] H.264/AAC MP4 dosyaları tarayıcıda oynatılır ve ileri-geri sarılabilir (Range).
- [ ] %5 altı izlemede "Devam Et" listesine eklenmez; %5–90 arasında eklenir ve kaldığı yerden devam eder; %90 üstünde izlendi olur ve listeden çıkar (birim ve entegrasyon testleri).
- [ ] Path traversal testleri geçer (`..`, mutlak yol, junction) (S3).
- [ ] Bozuk bir dosya tarama işini düşürmez; ScanIssue kaydı oluşur (S11).
- [ ] Uygulama yalnızca localhost'tan erişilebilir.

### Phase 4 — UI Foundation

> **Uygulama sırası (kullanıcı kararı, 2026-11-29):** 4.0 → 4.1 → **4.4** → 4.2 → 4.3 → 4.5 → 4.6. Kabuk ilk günden çok dilli yazılsın diye yerelleştirme altyapısı öne alındı.

| İB | İçerik | Büyüklük |
|---|---|:-:|
| 4.0 | "Gece Seansı" tasarım maketi (statik HTML, `docs/design/`): ana sayfa, detay, oynatıcı, galeri, yönetim. **Onay kapısı** | O |
| 4.1 | Sass hattı: Bootstrap 5.3.x Sass kaynakları `Styles/vendor`, AspNetCore.SassCompiler, `_variables` / `_utilities` / `_theme`. Bootstrap Icons ve Inter yerel kopyaları | K |
| 4.2 | Kabuk: MainLayout, sidebar (daraltılabilir), üst bar, mobil alt navigasyon ve offcanvas, "İçeriğe atla" bağlantısı | O |
| 4.3 | Tema: dark/light/sistem, `theme-init.js` (yanıp sönme yok), tercih saklama | K |
| 4.4 | Yerelleştirme altyapısı: `.resx` (tr, en, de), kültür seçimi, tarih/sayı/süre biçimleri | K |
| 4.5 | Ortak bileşenler: PosterCard, Shelf (scroll-snap), ProgressBar, EmptyState, Skeleton, Toast, OfflineBadge. Hata sayfaları | O |
| 4.6 | Phase 3 ekranlarının yeni tasarımla yeniden yazılması: ana sayfa hero ve şeritler, kütüphane, detay | O |

**Kabul kriterleri**

- [ ] Maket onaylanmıştır.
- [ ] Projede tema katmanı dışında CSS dosyası, `<style>` bloğu veya statik `style` özniteliği yoktur (otomatik kaynak taraması testi).
- [ ] **Harici kaynak yok testi:** Render edilen bütün sayfalarda dış adrese (`http(s)://` ile başlayan) referans yoktur (S5).
- [ ] Koyu, açık ve sistem temaları çalışır; sayfa yüklenirken tema yanıp sönmez.
- [ ] Masaüstü (≥1200 px), tablet (768 px) ve mobil (375 px) düzenleri kontrol edilmiştir (ekran görüntüleri Status.md'ye not edilir).
- [ ] Bütün işlevler klavye ile kullanılabilir; odak halkası görünür; temel axe/Lighthouse erişilebilirlik kontrolünde kritik hata yoktur.
- [ ] Arayüz Türkçe, İngilizce ve Almanca görüntülenebilir; koda gömülü kullanıcı metni yoktur.
- [ ] XSS testi: `<script>` içeren dosya adı ve başlıklar metin olarak görünür (S9).

### Phase 5 — Identity & Security (KT2)

| İB | İçerik | Büyüklük |
|---|---|:-:|
| 5.1 | Identity (Guid), `ApplicationUser`, `ProtectedUserStore` (ADR-0013), roller ve seed, migration | O |
| 5.2 | İlk kurulum sihirbazı + `SetupGateMiddleware` (yalnızca loopback) | O |
| 5.3 | Giriş/çıkış, kilitleme, rate limit, `UserSession` + `UserDevice`, aktif oturumlar sayfası, zorunlu parola değişikliği | O |
| 5.4 | Policy'ler, resource handler'lar, `AccessibleItems`, ebeveyn filtresi, **endpoint tarama testi** (ADR-0015) | O |
| 5.5 | Kullanıcı yönetimi, davet kodları, FamilyAdmin kapsamı, admin tarafından parola ve 2FA sıfırlama | O |
| 5.6 | TOTP 2FA: QR (QRCoder SVG), manuel anahtar, recovery code'lar, güvenilir cihaz, yeni cihaz bildirimi, admin için zorunlu 2FA, yeniden kimlik doğrulama policy'si, kullanıcı silme (yeniden kimlik doğrulamayla) | O |
| 5.7 | `reset-admin` CLI | K |
| 5.8 | HTTPS: sertifika üretimi, `.cer` indirme, yerel ağda dinleme, güvenlik başlıkları ve CSP, `X-MM-Request` CSRF başlığı. `docs/Security.md`, `Authentication.md`, `Two-Factor-Authentication.md`, `Installation.md` (sertifika, port, güvenlik duvarı, yönetici kurtarma) | O |

**Kabul kriterleri**

- [ ] Kullanıcı yokken her istek `/setup`'a yönlendirilir. `/setup` başka bir makineden açılmaz. Kurulumdan sonra kalıcı olarak kapanır.
- [ ] Veritabanında authenticator key şifreli, recovery code'lar hash'lidir (test, S7).
- [ ] Google ve Microsoft Authenticator ile gerçek cihazda QR kurulumu ve giriş yapılmıştır (manuel test notu).
- [ ] Endpoint tarama testi: erişimsiz kullanıcı ve yaş sınırlı Child senaryolarında bütün endpoint'ler 403/404 döner (S1, S2).
- [ ] FamilyAdmin yetki tablosunun (Architecture §5.5) her satırı için test vardır.
- [ ] 5 hatalı denemede kilitleme, rate limit 429, 2FA hatalı kod sayacı testleri geçer (S6).
- [ ] Tek bir oturum sonlandırıldığında o cihaz en geç 60 sn içinde çıkış yapar.
- [ ] `reset-admin`: yönetici yetkisiyle geçici parola üretir, 2FA'yı sıfırlar, oturumları kapatır, audit kaydı yazar. Yönetici yetkisi olmadan çıkış kodu 2 döner.
- [ ] Yerel ağdaki bir telefondan HTTPS ile bağlanılır (sertifika güvenilir olarak eklendikten sonra uyarısız). Özel ağ dışı IP testleri 403 döner.
- [ ] `X-MM-Request` başlığı olmayan durum değiştiren API çağrıları 403 döner (S10).

### Phase 6 — Media Management

| İB | İçerik | Büyüklük |
|---|---|:-:|
| 6.1 | Medya kaynakları: birden fazla disk ve klasör, `SourceHealthMonitor` (çevrimiçi/çevrimdışı/erişim yok), çevrimdışı rozeti, yeniden bağlanınca artımlı tarama; kütüphane adını düzenleme, klasör çıkarma, kütüphane silme (kullanıcı kararı, 2026-11-30) | O |
| 6.2 | Tam dosya adı ayrıştırıcıları: dizi, sezon, bölüm (`S01E02`, `1x02`, çok bölümlü), sürümler, parçalar, ekstralar, harici altyazı adları. **≥200 örnekli test seti** | B |
| 6.3 | Tarayıcı: diff, parmak izi ile taşınma tespiti, Missing durumu, ScanIssue, `FolderWatcher`, zamanlanmış tarama | B |
| 6.4 | Dizi, sezon ve bölüm modeli ile sayfaları; "Sıradaki Bölüm" | O |
| 6.5 | Yerel metadata: NFO okuyucu, gömülü etiketler, öncelik birleştirme, elle düzenleme, alan kilitleme, toplu düzenleme. Tür, etiket, kişi, koleksiyon | B |
| 6.6 | Görsel hattının tamamı: kaynak önceliği, aday kareler, HDR kare tone mapping, elle kare seçimi (zaman kaydırıcısı), görsel yükleme, dizi ve sezon kapakları | O |
| 6.7 | Eşleşmemiş içerik sayfası; içerik derecelendirmesi (kütüphane varsayılanı + öğe bazlı) | K |
| 6.8 | `docs/Media-Naming.md`, `docs/Media-Processing.md`; hedef ölçek seed aracı (P12) | K |
| 6.9 | Kütüphane sayfası sayfalama ve dosya indeksi (6.8 ölçümünden doğdu) | K |

**Kabul kriterleri**

- [ ] USB disk çıkarıldığında o kaynağın içeriği 60 sn içinde "Çevrimdışı" görünür; hiçbir kayıt silinmez. Disk takılınca çevrimiçi olur ve artımlı tarama başlar.
- [ ] Ayrıştırıcı test seti %100 geçer. Tanınmayan dosyalar Unmatched sayfasında görünür.
- [ ] Bir dosya yeniden adlandırıldığında veya başka klasöre taşındığında izleme geçmişi ve favori korunur (parmak izi testi).
- [ ] Silinen dosya 30 gün Missing durumunda kalır, sonra temizlenir (zaman taklitli test).
- [ ] NFO > gömülü etiket > dosya adı önceliği ve kilitli alanların yeniden taramada korunması test edilmiştir.
- [ ] Elle kare seçimi ve görsel yükleme çalışır. Yüklenen görsel yeniden kodlanır (S12).
- [ ] Değişmemiş 165.000 dosyalık sentetik ağaçta yeniden tarama < 3 dk.
- [ ] Junction içeren klasörler izlenmez (S3).

### Phase 7 — Playback (KT3)

| İB | İçerik | Büyüklük |
|---|---|:-:|
| 7.1 | Oynatıcı arayüzü (`player.js`): özel kontroller, klavye kısayolları, tam ekran, PiP, hız, chapter'lar, otomatik gizlenen kontroller, heartbeat | B |
| 7.2 | `ClientProfile` (tarayıcı yetenek ölçümü) + `PlaybackDecisionService` + gerekçe kaydı. Karar matrisi testleri | O |
| 7.3 | Altyazılar: WebVTT dönüştürme ve cache, harici altyazı, zaman kaydırma, görüntü tabanlı altyazı uyarısı | O |
| 7.4 | HLS oturum yöneticisi: DirectStream (remux), hls.js entegrasyonu, sarma ile yeniden başlatma, heartbeat zaman aşımı, temizlik | B |
| 7.5 | Transcoding: libx264 ve h264_nvenc profilleri, otomatik geri düşme, eşzamanlılık sınırı, disk kontrolü, kullanıcı izni ve bitrate, burn-in altyazı | B |
| 7.6 | Ses parçası değiştirme (akışı yeniden başlatarak), son seçimlerin hatırlanması | K |
| 7.7 | Otomatik sonraki bölüm, intro/outro işaretleme (elle) ve "Atla" düğmesi | O |
| 7.8 | Aktif yayınlar görünümü (basit), `docs/Transcoding.md` | K |

**Kabul kriterleri**

- [ ] Test matrisi tarayıcıda oynatılır: MP4 H.264/AAC (DirectPlay), MKV H.264/AC3 (DirectStream), MKV HEVC 10-bit (Transcode), çoklu ses parçası, SRT/ASS/PGS altyazı. Chrome ve Edge masaüstü + bir mobil tarayıcı.
- [x] Her kararın gerekçesi loglanır ve aktif yayınlar görünümünde görünür.
- [ ] NVENC kullanılamıyor taklit edildiğinde libx264'e geçilir.
- [x] Transcode sırasında sarma < 4 sn. Sekme kapandığında 60 sn içinde FFmpeg süreci sonlanır ve dizin silinir.
- [x] Sunucu süreci zorla sonlandırıldığında yetim FFmpeg kalmaz.
- [x] Eşzamanlılık sınırı aşılınca kullanıcı anlaşılır bir mesaj görür.
- [x] Altyazı zaman kaydırma ±10 sn aralığında çalışır.
- [x] Bölüm bitince sıradaki bölüm geri sayımla başlar ve iptal edilebilir.
- [x] Bütün oynatıcı işlevleri klavye ile kullanılabilir.

### Phase 8 — Photo Gallery (KT4)

| İB | İçerik | Büyüklük |
|---|---|:-:|
| 8.1 | Photos kütüphane türü, tarama, `PhotoMetadata`, EXIF okuma (MetadataExtractor), çekim tarihi kaynağı | O |
| 8.2 | SkiaSharp: yön düzeltmesi, küçültülmüş decode, `grid` ve `view` WebP, GIF ilk kare, desteklenmeyen format işaretleme | O |
| 8.3 | Klasör/albüm görünümü ve zaman çizelgesi (yıl/ay, keyset sayfalama, yapışkan başlıklar) | O |
| 8.4 | Görüntüleyici (`gallery.js`): klavye, dokunmatik kaydırma, yakınlaştırma, EXIF paneli, slayt gösterisi, orijinali indirme | O |
| 8.5 | Galerideki videolar (Video hattı), "Bu Gün Geçmişte" şeridi, `docs/Photos.md` | K |

**Kabul kriterleri**

- [x] EXIF yönü 1–8 olan test görselleri doğru gösterilir.
- [x] 100 MP sentetik görsel işlenirken bellek artışı < 500 MB (P8).
- [x] 100.000 kayıtlık sentetik zaman çizelgesinde sayfa yükleme p95 < 300 ms ve akıcı kaydırma. (İB 11.1: p95 10 ms; akıcı kaydırma tarayıcıda kontrol edilecek)
- [x] HEIC ve RAW dosyaları "desteklenmeyen format" olarak listelenir, hata üretmez.
- [x] Galeri erişim ve ebeveyn kuralları videolarla aynıdır (endpoint tarama testine dahil).

### Phase 9 — Advanced Features

| İB | İçerik | Büyüklük |
|---|---|:-:|
| 9.1 | `TextNormalizer` + FTS5 `search_index` + artımlı güncelleme + global arama (video, fotoğraf, kişi) + filtreler ve sıralama | B |
| 9.2 | Favoriler ve izleme listesi sayfaları, izleme geçmişi | K |
| 9.3 | Bildirimler (uygulama içi, Blazor circuit ile canlı), bildirim zili | O |
| 9.4 | Basit yerel öneriler (izlenen türlere göre izlenmemiş içerik) | K |
| 9.5 | Arka plan işleri ekranı: canlı ilerleme, iptal, tekrar deneme, hata ayrıntısı | O |

**Kabul kriterleri**

- [x] "ışık", "ISIK", "Işık" ve "isik" aramaları aynı sonuçları döndürür; Almanca "Strasse" ↔ "Straße" ve "Muller" ↔ "Müller" eşleşir.
- [x] Arama p95 < 200 ms (170.000 öğe). (İB 11.1: 169 ms; docs/Performance.md)
- [x] Arama sonuçları erişim ve ebeveyn filtresine uyar (Child testi).
- [x] Tarama ilerlemesi yönetim ekranında sayfa yenilemeden güncellenir.
- [x] İş iptali ilgili FFmpeg sürecini de sonlandırır.

### Phase 10 — Administration

| İB | İçerik | Büyüklük |
|---|---|:-:|
| 10.1 | Admin Dashboard (istatistikler, aktif yayınlar, son işler, kaynak durumları), Server Information (port, adresler, sertifika parmak izi, FFmpeg/NVENC) | O |
| 10.2 | Sunucu ayarları ekranları (oynatma, transcoding, görsel üretimi, tarama, güvenlik) | O |
| 10.3 | Activity ve Audit log görüntüleyici (filtreleme, sayfalama), log dosyası indirme | K |
| 10.4 | Backup: manuel ve zamanlanmış, saklama politikası, doğrulama, **yedek parolası ile taşınabilir anahtar** (T1) | O |
| 10.5 | Restore: bakım modu, öncesinde yedek, yeniden başlatma; farklı makine senaryosu | O |
| 10.6 | Depolama yönetimi (cache boyutu, temizlik, yetim dosyalar), bakım işleri, `docs/Backup-Restore.md`, `docs/Configuration.md` | K |

**Kabul kriterleri**

- [x] Yedek → farklı veri dizinine restore → bütün kullanıcılar ve 2FA çalışır (yedek parolasıyla). Parolasız senaryoda 2FA sıfırlama uyarısı ve akışı çalışır (S8). (İB 10.5, `RestoreTests`; başka makine, anahtar dosyaları bozularak taklit edilir)
- [ ] Restore sırasında yeni istekler bakım sayfasını görür; restore sonrası uygulama kendini toparlar.
- [x] Bozuk yedek dosyası doğrulamada reddedilir (İB 10.4).
- [x] Audit log'da giriş, başarısız giriş, rol değişimi, parola/2FA sıfırlama, kütüphane silme, backup ve restore kayıtları bulunur. (İB 10.3–10.5)

### Phase 11 — Quality & Release (KT5)

| İB | İçerik | Büyüklük |
|---|---|:-:|
| 11.1 | Performans testleri: hedef ölçek seed'i ile Risks.md §2.1 metrikleri; darboğaz giderme | B |
| 11.2 | Güvenlik denetimi: Risks.md §1 tablosunun tamamı; dış bağlantı izleme (S5); bağımlılık lisans ve sürüm listesi | O |
| 11.3 | Erişilebilirlik denetimi (WCAG 2.2 AA kontrol listesi) | O |
| 11.4 | Publish (`win-x64` self-contained), `install.ps1`, `update.ps1` (geri dönüş), `uninstall.ps1`, güvenlik duvarı kuralları (gelen: Private + LocalSubnet; giden engelleme yalnızca `-BlockOutbound` ile, varsayılan kapalı: T2) | O |
| 11.5 | Kullanıcı dokümantasyonu: Installation, Deployment, kullanıcı rehberi (TR); sürüm notları v1.0 | K |

**Kabul kriterleri**

- [ ] Risks.md §2.1'deki bütün performans hedefleri ölçülmüş ve karşılanmıştır (sapmalar raporlanıp onaylanmıştır). — Veritabanı/HTTP, dönüştürme ve yeniden tarama hedefleri karşılandı (docs/Performance.md). Kalan: Direct Play (tarayıcı), bellek hedefinin FFmpeg dahil yorumu (onay bekliyor)
- [x] Risks.md'deki her güvenlik riski için doğrulama yapılmış ve sonuç kaydedilmiştir. (İB 11.2: docs/Security-Audit.md; S4/S7/S16'nın kurulum parçaları İB 11.4'te)
- [ ] Ağ izleme sırasında (tarama, oynatma, transcoding, yedekleme) uygulamanın **hiçbir dış bağlantı kurmadığı** doğrulanmıştır. — İB 11.2: statik denetimler + başlangıç/boşta çalışma zamanı kontrolü; tarama/oynatma/dönüştürme sırasında elle (FFmpeg gerekli)
- [ ] Temiz bir Windows 11 kullanıcı oturumunda `install.ps1` → servis çalışır → telefondan erişilir. `update.ps1` başarısız güncellemede geri döner. `uninstall.ps1` veriyi korur.
- [ ] Bilgisayar yeniden başlatıldığında servis otomatik açılır; USB disk geç takılsa da sorun çıkmaz.

---

## 3. Fazlar arası kurallar

- **Şema değişiklikleri:** Her faz yalnızca kendi kullandığı entity'leri ekler (kullanılmayan kod bırakılmaz). Migration adları faz ve iş birimi numarasıyla başlar (`P3_1_MediaCore`).
- **Endpoint tarama testi** Phase 5'ten itibaren her yeni endpoint için zorunludur.
- **Harici kaynak yok testi** Phase 4'ten itibaren her derlemede çalışır.
- **Status.md** her iş biriminden sonra güncellenir.
- **Kapsam değişikliği:** P0.md'de olmayan bir özellik istenirse önce P0.md ve bu yol haritası güncellenir, sonra kodlanır.
