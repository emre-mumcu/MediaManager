# Proje Durumu

> Bu dosya projenin kalıcı hafızasıdır. Oturum kaybolursa çalışma buradan devam eder.
> Her iş biriminin, turun ve fazın sonunda güncellenir (bkz. CLAUDE.md §0).

**Son güncelleme:** 2026-12-06
**Güncel faz:** Phase 11 — Quality & Release
**Güncel adım:** İB 11.5 tamamlandı. Phase 11 kodlama işleri bitti; v1.0 için yalnızca elle kontroller kaldı (aşağıda "v1.0 öncesi elle kontroller")

---

## Faz ilerlemesi

| Faz | Durum |
|---|---|
| Phase 1 — Analysis & Architecture | ✔ Tamamlandı (2026-11-29) |
| Phase 2 — Foundation | ✔ Tamamlandı (2026-11-29); 7b (NVENC) ortam koşulu olarak kabul edildi |
| Phase 3 — Walking Skeleton | ✔ Tamamlandı (2026-11-29); ScanIssue İB 6.3a'da tamamlandı |
| Phase 4 — UI Foundation | ✔ Tamamlandı (2026-11-29); kabul maddeleri 5 (375 px) ve 6 (Lighthouse) kullanıcı kontrolünde |
| Phase 5 — Identity & Security | ✔ Otomatik kriterler tamamlandı (2026-11-30); kriter 3 ve 9 telefonla kullanıcı testinde |
| Phase 6 — Media Management | ✔ Tamamlandı (2026-12-01); kişi fotoğrafları ertelendi |
| Phase 7 — Playback | ✔ Tamamlandı (2026-12-02); kabul kriterleri 1 ve 3 kısmen (aşağıda) |
| Phase 8 — Photo Gallery | ✔ Kodlandı (2026-12-06); kabul 3 İB 11.1 ile ölçüldü (p95 10 ms), tarayıcı kontrolü bekliyor |
| Phase 9 — Advanced Features | ✔ Kodlandı (2026-12-06); kabul 2 İB 11.1 ile ölçüldü (arama p95 169 ms), canlı ekranlar tarayıcı kontrolü bekliyor |
| Phase 10 — Administration | ✔ Tamamlandı (2026-12-06); restore sonrası yeniden başlatma elle denenmedi |
| Phase 11 — Quality & Release | ✔ Kodlandı (2026-12-06; 11.1–11.5); elle kontroller bekliyor |

---

## Geliştirme ortamı (2026-11-29 itibarıyla doğrulandı)

| Bileşen | Durum |
|---|---|
| .NET SDK | 11.0.100 (ASP.NET Core runtime 11.0.0) |
| Git | 2.56.1; yerel depo, `main` dalı, uzak depo yok |
| FFmpeg / FFprobe | 9.0.2 (gyan.dev full build), `C:\FFmpeg\bin`, PATH'te |
| NVENC | `h264_nvenc`, `hevc_nvenc`, `av1_nvenc` FFmpeg'de mevcut |
| Donanım | AMD Ryzen 9 8940HX, NVIDIA RTX 5070 Laptop GPU |
| Node.js | Yok (gerekmiyor) |
| IDE | Visual Studio yok; `dotnet` CLI ile geliştirme |
| Disk | Depo A: (≈45 GB boş). Geliştirme verisi `C:\ProgramData\MediaManager-Dev\` |
| Test medyası | `TestVideo/` (depo kökü, `.gitignore`'da; kullanıcı dolduracak) |

---

## Alınan kararlar (Tur 1)

Ayrıntılar P0.md ve CLAUDE.md'ye işlendi.

| # | Karar | Kayıt |
|---|---|---|
| 1 | UI modeli yalnızca Blazor Web App (Static SSR + Interactive Server) | ADR-0001 |
| 2 | **Bootstrap 5** (5.3.x) kullanılır; Bootstrap 6 alpha olduğu için kullanılmaz | ADR-0002 |
| 3 | **Tamamen çevrimdışı / izole sistem.** Hiçbir harici metadata servisi (TMDB vb.), CDN, telemetri, e-posta yok | ADR-0003 |
| 4 | Kapak/backdrop görselleri videodan alınan kareden üretilir (varsayılan 1. dakika, siyah kare atlanır); kullanıcı başka kare seçebilir veya görsel yükleyebilir | ADR-0003, P0 §6 |
| 5 | hls.js istisnası (yerel dosya) | ADR-0004 |
| 6 | Yalnızca localhost + yerel ağ; internet erişimi yok; özel ağ dışı IP'ler reddedilir; self-signed HTTPS | ADR-0005 |
| 7 | Port 11977; doluysa 12977, 13977, … 19977 | ADR-0005 |
| 8 | NVENC (h264_nvenc) v1'de libx264'ün yanında ikinci encoder | ADR-0006 |
| 9 | **Fotoğraf galerisi** v1 kapsamına alındı (Phase 8). Müzik v1 dışında | P0 §6A |
| 10 | `MediaManager.exe reset-admin` ile yerel yönetici kurtarma | P0 §5 |
| 11 | İzleme eşikleri: <%5 "Devam Et"e eklenmez, ≥%90 izlendi | P0 §7 |
| 12 | Birden fazla disk/klasör medya kaynağı; bağlı olmayan kaynak "Çevrimdışı" gösterilir, içerik silinmez | P0 §6 |
| 13 | Proje kapalı/kişisel; dağıtılmayacak | P0 §1 |
| 14 | Hedef ölçek: 10.000 film, 50.000 bölüm, 100.000 fotoğraf, 10 kullanıcı, 2 eşzamanlı transcoding | P0 §15 |
| 15 | Varsayılan arayüz dili Türkçe | P0 §8 |
| 16 | Geliştirme verisi `C:\ProgramData\MediaManager-Dev\` | P0 §16 |
| 17 | Git: yerel `main`; her iş birimi kullanıcı onayıyla commit | CLAUDE.md §1 |
| 18 | Phase 3'te kimlik doğrulama yok → uygulama yalnızca localhost dinler | P0 §19 |
| 19 | Bootstrap Sass kaynakları depoya kopyalanır (Node yok); tema derlemesindeki Sass deprecation uyarıları kapsam dışı | P0 §2 |
| 20 | Otomatik test medyası FFmpeg ile sentetik üretilir | P0 §17 |
| 21 | E-posta/SMTP özellikleri yok; parola sıfırlama admin veya `reset-admin` ile | P0 §5 |

---

## Alınan kararlar (Tur 2, onaylandı)

Kaynaklar: [Architecture.md](Architecture.md), [Database-Design.md](Database-Design.md), ADR-0007 … ADR-0026.

| # | Karar | Kayıt |
|---|---|---|
| K1 | `tests/MediaManager.Testing` test yardımcı projesi (yalnızca testler referans verir) | Architecture §4, CLAUDE.md §3 |
| K2 | FamilyAdmin yetki tablosu | Architecture §5.5 |
| K3 | Gerçek zamanlı bildirimler Blazor circuit'i üzerinden, ayrı SignalR hub'ı yok | ADR-0023 |
| K4 | Görsel kimlik "Gece Seansı": lacivert-siyah, kehribar `#F2B544`, Inter. Phase 4'te maket | Architecture §8 |
| K5 | Phase 2–4 localhost'ta HTTP, Phase 5'ten itibaren HTTPS | ADR-0025 |
| K6 | NAS yok: servis sanal hesapla çalışır; UNC desteği kodda kalır ama test edilmez | Architecture §9, §11 |
| — | Diğer bütün Tur 2 kararları: TPH, GUID v7, UTC tarihler, UserItemData, şifreli 2FA, sunucu tarafı oturumlar, merkezi erişim kontrolü, Channels iş kuyruğu, SQLite yazma kapısı, parmak izi, HLS + Job Object, SkiaSharp + MetadataExtractor, Türkçe arama, Bootstrap/Blazor kuralları, self-contained servis, paketler | ADR-0007 … ADR-0026 |

## Alınan kararlar (Tur 3, onaylandı)

Kaynaklar: [Risks.md](Risks.md), [Roadmap.md](Roadmap.md).

| # | Karar | Kayıt |
|---|---|---|
| T1 | Yedeğe, yedek parolasıyla şifrelenmiş taşınabilir anahtar kopyası eklenir (başka makinede restore için) | Risks.md S8, Roadmap İB 10.4 |
| T2 | Giden bağlantı engelleme kuralı isteğe bağlı (`-BlockOutbound`), **varsayılan kapalı**. Asıl güvence uygulamanın dış bağımlılık içermemesi | Risks.md S5 |
| T3 | Performans hedefleri kabul edildi | Risks.md §2.1 |
| — | IPv6 aynı önek kuralı; güvenlik duvarı Private + LocalSubnet | ADR-0005 eki, P0 §5 |
| — | Durum değiştiren JS API'leri için `X-MM-Request` başlığı | Architecture §5.2 |

## Açık sorular

Yok.

---

## Phase 2 iş birimleri

| İB | İçerik | Durum |
|---|---|---|
| 2.1 | Solution iskeleti, build ayarları, paket yönetimi, projeler | ✔ Build 0 uyarı, 9/9 test |
| 2.2 | Hosting: veri dizinleri, yapılandırma, Serilog | ✔ Build 0 uyarı, 36/36 test, çalıştırma doğrulandı |
| 2.3 | PortSelector, loopback dinleme, LocalNetworkOnlyMiddleware | ✔ Build 0 uyarı, 85/85 test, çalıştırma doğrulandı |
| 2.4 | Persistence: DbContext, interceptor, collation, ilk migration | ✔ Build 0 uyarı, 126/126 test, çalıştırma doğrulandı |
| 2.5 | Data Protection, FFmpeg locator/NVENC, Job Object, health checks | ✔ Build 0 uyarı, 161/161 test, çalıştırma doğrulandı |
| 2.6 | Sentetik test medyası, WebApplicationFactory tabanı, Development-Guide | ✔ Build 0 uyarı, 176/176 test |

### İB 2.1 notları

- Test çalıştırıcısı: xUnit v3 4.x, **Microsoft.Testing.Platform** üzerinde çalışır (`global.json` → `test.runner`). VSTest paketleri (`Microsoft.NET.Test.Sdk`, `xunit.runner.visualstudio`) gerekmez. Komut: `dotnet test --solution MediaManager.slnx`.
- Testi olmayan test projeleri "sıfır test" (çıkış kodu 8) bildirir; genel sonuç başarılıdır. Testler ilgili iş birimlerinde eklenecek.
- Derlemede zorlanan kurallar: IDE0005 (kullanılmayan using), IDE0161 (file-scoped namespace), CA1304/1305/1307/1309/1310/1311 (kültür ve karşılaştırma). Doğrulandı.
- Mimari testler (Web.Tests/Architecture): katman bağımlılık yönü ve `src/` lock dosyalarında telemetri paketi olmaması.
- **Bilgi:** Test araçları dolaylı olarak `Microsoft.ApplicationInsights` ve `Microsoft.Testing.Extensions.Telemetry` getiriyor (yalnızca tests/). Telemetri, geliştirme makinesinde kullanıcı ortam değişkenleri `TESTINGPLATFORM_TELEMETRY_OPTOUT=1` ve `DOTNET_CLI_TELEMETRY_OPTOUT=1` ile kapatıldı (kullanıcı onayıyla, 2026-11-29).
- `dotnet sln add` referans verilen projeleri de otomatik eklediği için `.slnx` elle yazıldı.

### İB 2.2 notları

- `AppPaths` (çözümlenmiş dizinler) Application/Abstractions'tadır, çünkü Infrastructure de kullanacak; çözümleme `Web/Hosting/AppPathsResolver`'dadır (Architecture.md güncellendi).
- Yapılandırma anahtarları: `MediaManager:Storage:{DataRoot, CacheDirectory, TranscodingDirectory, BackupDirectory}` (mutlak yol zorunlu). `Data\appsettings.Local.json` isteğe bağlıdır.
- Loglar: `{DataRoot}\Logs\mm-YYYYMMDD.log`, günlük rotasyon, 30 dosya, 50 MB'ta bölme, InvariantCulture. Hassas alan maskeleme `SensitivePropertyMasker` ile yapılır; istek logunda query string yoktur.
- `launchSettings.json`: `dotnet run` Development ortamında `http://127.0.0.1:11977` üzerinde çalışır (İB 2.3'te PortSelector ile değiştirilecek).
- Çalıştırma doğrulaması: `C:\ProgramData\MediaManager-Dev\{Data,Cache,Uploads,Transcoding,Backups,Logs}` oluştu; log satırlarında korelasyon kimliği var.

### İB 2.3 notları

- Yapılandırma anahtarı: `MediaManager:Network:Port` (boş = otomatik 11977 → … → 19977; dolu = sabit, doluysa hata).
- Dinleme: yalnızca `127.0.0.1` ve `::1` (Phase 5'e kadar). `launchSettings.json`'daki `applicationUrl` kaldırıldı; adresi Kestrel yapılandırması belirler.
- `LocalNetworkPolicy`: özel IPv4, IPv4 link-local, IPv6 loopback/ULA/link-local, sunucunun kendi global IPv6 önekleri (yalnızca /48 ve daha dar). `RemoteIpAddress` boşsa reddeder; bu nedenle İB 2.6'daki `WebApplicationFactory` tabanı test isteklerine loopback adresi atamalıdır.
- Çalıştırma doğrulaması: yalnızca `127.0.0.1:11977` ve `[::1]:11977` dinlendi; ikinci örnek 12977'ye geçip uyarı logladı; sabit ve dolu port açık bir hata mesajıyla süreci sonlandırdı.

### İB 2.4 notları

- Veritabanı: `{Data}\mediamanager.db` (WAL). Her bağlantıda pragma'lar ve `MM_TR` collation (`SqliteConnectionSetupInterceptor`).
- İlk migration: `P2_4_SystemTables` (ServerSetting, BackgroundJob, AuditLog). Kullanıcı FK'leri (RequestedByUserId, UserId) Identity ile İB 5.1'de eklenecek.
- Migration komutu: `dotnet ef migrations add <Ad> --project src\MediaManager.Infrastructure --startup-project src\MediaManager.Infrastructure --output-dir Persistence\Migrations` (design-time factory web host'unu başlatmaz). Migration dosyaları `.editorconfig`'de üretilmiş kod olarak işaretli.
- `dotnet-ef` 11.0.0 **global araç** olarak kuruldu (kullanıcı onayıyla).
- Plandan sapmalar:
  - `IClock` yerine .NET `TimeProvider` (gereksiz soyutlama yok).
  - `IDbWriteGate` Phase 3'e kaldırıldı (ilk toplu yazan iş orada).
  - Domain klasörü `System/` yerine `Operations/` (namespace gölgeleme).
  - `AuditLog.Actor` TEXT yerine int enum.
  - `TestDatabase` ve `TemporaryDirectory` yardımcıları İB 2.6 yerine bu birimde `MediaManager.Testing`'e eklendi.
- Testlerde async çağrılara `TestContext.Current.CancellationToken` verilir (xUnit1051 derlemede zorunlu).
- Çalıştırma doğrulaması: ilk açılışta migration uygulandı; ikinci açılışta "şema güncel", gereksiz yedek alınmadı. Migration öncesi yedek senaryosu entegrasyon testiyle doğrulandı.

### İB 2.5 notları

- Hedef platform `net11.0-windows` (DPAPI ve Job Object Windows API'leri; CA1416 uyarısı olmadan).
- Data Protection: `{Data}\keys`, makine kapsamlı DPAPI. Anahtarın şifreli yazıldığı ve yeniden başlatmada korunduğu testle doğrulandı.
- `ProcessRunner`: `ArgumentList` (enjeksiyon yok), 64 KB çıktı sınırı, zaman aşımı/iptalde süreç ağacı sonlandırılır, her süreç Job Object'e atanır. Job kapanınca sürecin sonlandığı testle doğrulandı.
- Yapılandırma anahtarı: `MediaManager:FFmpeg:Directory` (boş = PATH). En düşük sürüm 7.0.
- `/health`: JSON (database, ffmpeg, nvenc, disk). İB 5.4'ten beri yalnızca yöneticilere açık (`Administrator` policy'si).
- **NVENC (2026-11-30 itibarıyla kullanılabilir; sürücü güncellendi, `/health` Healthy):** Önceki durum: FFmpeg 9.0.2, NVENC API 13.1 ve **NVIDIA sürücüsü ≥ 610.00** istiyor; kurulu sürücü **577.05**. Uygulama bunu doğru tespit ediyor, nedeni `/health` ve logda gösteriyor ve yazılım encoder'ına düşüyor. Sürücü güncellenince ek bir değişiklik gerekmeden NVENC etkinleşir. Phase 2 kabul kriterindeki "NVENC kullanılabilir" maddesi sürücü güncellemesine bağlı.

### İB 2.6 notları

- `SyntheticMediaGenerator` (MediaManager.Testing): 5 profil + kesik (bozuk) MP4; 160×90, 10 fps. Profiller FFprobe ile doğrulandı.
- Bozuk dosya, `faststart` olmadan üretilip kesilir (moov atom'u kaybolur); `faststart`'lı MP4 kesildiğinde FFprobe hata vermediği için bu yol seçildi.
- `MediaManagerWebFactory` Roadmap'te Testing projesine planlanmıştı; yalnızca Web.Tests kullandığı için `MediaManager.Web.Tests/Infrastructure` içine konuldu (Infrastructure.Tests'in Web'e bağımlı olmaması için).
- `TemporaryDirectory.Dispose` silmeyi birkaç kez dener (virüs tarayıcısının kısa süreli kilidi nedeniyle bir kez boş dizin kalmıştı); temizlik hatası testi başarısız kılmaz.
- `docs/Development-Guide.md` yazıldı (gereksinimler, komutlar, yapılandırma anahtarları, test yardımcıları, TestVideo, paket ekleme, sorun giderme).

## Phase 2 kabul kriterleri (Roadmap.md §2)

| # | Kriter | Sonuç | Kanıt |
|---|---|---|---|
| 1 | Build uyarısız, testler başarılı | ✔ | 0 uyarı / 0 hata; 176/176 test (iki ardışık çalıştırmada) |
| 2 | `127.0.0.1:11977`'de açılır; doluysa 12977; sabit port doluysa açık hata | ✔ | `PortSelectorTests`; İB 2.3 çalıştırma doğrulaması |
| 3 | Yalnızca loopback dinlenir (S19) | ✔ | `TcpPortProbeTests`; `Get-NetTCPConnection` ile `127.0.0.1` ve `::1` |
| 4 | `LocalNetworkOnlyMiddleware` test matrisi | ✔ | `LocalNetworkPolicyTests` (28 durum) + uçtan uca `StartupTests` |
| 5 | Veritabanı WAL modunda; `MM_TR` Türkçe sıralama testi | ✔ | `SqliteConnectionSetupTests`, `TurkishCollationTests`; `-wal` dosyası |
| 6 | Bekleyen migration varken otomatik yedek | ✔ | `DatabaseMigratorTests` |
| 7a | `/health` FFmpeg 9.0.2'yi gösterir | ✔ | Çalıştırma çıktısı |
| 7b | `/health` NVENC'i "kullanılabilir" gösterir | ✔ | 2026-11-30: sürücü güncellendi; log "NVENC kullanılabilir", `/health` Healthy (İB 5.4 tarayıcı kontrolü) |
| 7c | FFmpeg yokken "kullanılamıyor" + uygulama açılır | ✔ | `Missing_ffmpeg_is_reported_but_application_keeps_serving` |
| 8 | Job Object: üst süreç kapanınca alt süreç sonlanır | ✔ | `WindowsJobObjectTests` |
| 9 | Sentetik medya ≥ 5 profil; FFmpeg yoksa atlanır | ✔ | `SyntheticMediaTests` (5 profil + bozuk dosya + 150 sn video) |
| 10 | Log maskeleme (S14) | ✔ | `SensitivePropertyMaskerTests` |

**Karar (2026-11-29):** Phase 2 kabul edildi; 7b "ortam koşulu" olarak not edildi. **Açık eylem (kullanıcı):** NVIDIA sürücüsünü ≥ 610.00'a güncellemek — yapıldı (621.47, 2026-12-01).

---

## Phase 3 iş birimleri

| İB | İçerik | Durum |
|---|---|---|
| 3.1 | Domain ve migration: MediaLibrary, LibraryFolder, MediaItem (Movie, Video), MediaFile, MediaStream, Artwork, UserItemData | ✔ Build 0 uyarı, 251/251 test, gerçek DB'de migration doğrulandı |
| 3.2 | Film adı ayrıştırıcı, tarama işi, SafePathResolver, FFprobe istemcisi | ✔ Build 0 uyarı, 316/316 test (uçtan uca tarama dahil) |
| 3.3 | Kapak üretimi (kare seçimi, SkiaSharp), `/api/img` | ✔ Build 0 uyarı, 353/353 test + TestVideo (10 gerçek video) |
| 3.4 | Minimal arayüz, `/api/stream` (Range) | ✔ Build 0 uyarı, 373/373 test (+1 isteğe bağlı), gerçek uygulamada TestVideo ile doğrulandı |
| 3.5 | WatchProgressPolicy (%5/%90), `/api/progress`, Devam Et | ✔ Build 0 uyarı, 406/406 test (+1 isteğe bağlı; 3 ardışık çalıştırma), gerçek uygulamada ve tarayıcıda doğrulandı |

### İB 3.1 notları

- Migration `P3_1_MediaCore`. Yalnızca Phase 3'te kullanılan sütunlar eklendi (Database-Design "Uygulama durumu").
- Klasör kuralları Domain'de: mutlak yol, normalizasyon (`/`, `..`, sondaki ayraç), büyük/küçük harf duyarsız tekrar ve iç içe klasör yasağı. Veritabanında da `NOCASE` benzersiz index (savunma derinliği).
- `MediaFile.RelativePath` alan düzeyinde doğrulanır: mutlak yol, sürücü harfi, `..`, `.` ve boş bölüm reddedilir (Risks.md S3, ilk savunma hattı).
- `SortTitle` sütunu `MM_TR` collation'ında; LINQ `OrderBy` ile Türkçe sıralama testle doğrulandı.
- `TextFolding` Domain/Common'a eklendi (ADR-0021'deki `TextNormalizer` yerine; ad benzersizliği ve arama ortak kullanır).
- Domain klasörü `Artwork/` yerine `Artworks/` (sınıf adıyla namespace çakışması).
- Gerçek geliştirme veritabanında ilk migration öncesi yedek alındı: `Backups\mm-premigration-20261129-143439.db`.

### İB 3.2 notları

- Akış: `IJobQueue.EnqueueAsync(LibraryScan)` → `JobWorker` → `LibraryScanJobHandler` (`LibraryScanner`) → `ProbeBatch` işi → `MediaProbeService` → `FfprobeClient` (4 paralel, 30 sn zaman aşımı).
- `MovieNameParser`: bütün yıl adayları toplanır, parantezli yıl tercih edilir, yoksa en sondaki makul yıl (`Blade Runner 2049 (2017)`, `1917.2019.1080p`). Movies kütüphanesinde yıl bulunamazsa öğe `Video` olur (eşleşmemiş).
- SafePathResolver `LibraryFolder.ResolveFullPath` olarak Domain'de. `LocalMediaFileSystem` gizli/sistem dosyalarını ve reparse point'leri (junction, symlink, OneDrive yalnızca-bulut dosyaları) atlar; junction testi doğrulandı (S3).
- `IDbWriteGate` eklendi; tarayıcı 500'lük, analiz 32'lik gruplarla kaydeder.
- `JobWorker`: tek işçi (Phase 3); başlangıçta Running → Interrupted kurtarma; başarısız iş üstel bekleme ile en fazla 3 kez yeniden denenir; iş durumu ayrı DbContext'te tutulur. Kullanıcı tarafından iş iptali Phase 9'da (iş yönetimi ekranı) gelecek.
- Çevrimdışı klasör `Offline` işaretlenir, içeriği silinmez. FFprobe yoksa analiz işi başarısız olur ve dosyalar analiz edilmemiş kalır (FFmpeg kurulunca tekrar çalıştırılabilir).
- Test yardımcıları: `MediaManager.Testing/Fakes.cs` (FakeMediaFileSystem, FakeMediaProbe, PassThroughWriteGate, RecordingProgress, FixedTimeProvider).
- Phase 3 kapsamı dışında bırakılanlar (Phase 6): bir filmin birden çok dosyasını tek öğede toplama, Missing durumu ve taşınma tespiti, ScanIssue kaydı, dizi ayrıştırma.

### İB 3.3 notları

- İş zinciri: LibraryScan → ProbeBatch → **ArtworkBatch** (düşük öncelik, 2 paralel öğe).
- `FrameSelectionPolicy`: t0 = 60 sn (`MediaManager:Artwork:FrameSeconds`) veya kısa videoda %10; adaylar t0, +15, +30, +60 sn, %25, %50; luma ortalaması < 20 veya sapması < 6 olan kare reddedilir; hiçbiri uygun değilse ilk alınan kare kullanılır.
- Kare `-map 0:<video akışı>` ile asıl videodan alınır (gömülü kapak değil); en fazla 1920 px, 8-bit RGB PNG, `{Cache}\tmp` altında geçici.
- SkiaSharp: poster 2:3 merkez kırpma (≤ 600 px), backdrop ≤ 1920 px, thumb ≤ 400 px, WebP %82; küçük kaynak büyütülmez; geçici dosyaya yazılıp atomik taşınır. Yol: `artwork\{id son 2 hane}\{id}\`.
- `/api/img/{itemId}/{poster|backdrop|thumb}?v=`: ETag = sürüm (304), güncel `v` → `immutable`, aksi halde `no-cache`. Cache yolu kök dışına çıkamaz (alan kuralı + uç nokta kontrolü; S3).
- Kullanıcı ve yerel dosya kaynaklı görsellere dokunulmaz; video karesi kaynaklılar yenilenir.
- `LibraryFolder.ResolveFullPath(folderPath, relativePath)` statik sürümü eklendi (tekrarlanan mantık kaldırıldı).
- Application'daki klasör/namespace `Artworks` (Domain'deki `Artwork` tipiyle çakışmasın diye).
- **Gerçek video doğrulaması:** `TestVideo/` (10 klip) → 10 sn'de tarandı, analiz edildi, 10 kapak üretildi; hiçbiri siyah/geçiş karesi değil. İsteğe bağlı test: `MM_RUN_TESTVIDEO=1`.
- **Phase 4 tasarım notu:** 2:3 merkez kırpma müzik kliplerinde fazla yakın kadraj üretebiliyor (ağız, yüz). Kişisel video/klip kütüphanelerinde yatay (16:9, thumb/backdrop) kartlar önerilecek; filmlerde 2:3 poster kalır.
- Kapsam dışı (İB 6.6): HDR kare tone mapping (HDR videoların kapağı soluk görünebilir), yerel görsel/gömülü kapak önceliği, elle kare seçimi ve görsel yükleme.
- Erişim kontrolü `/api/img`'ye İB 5.4'te eklendi.

### İB 3.4 notları

- Blazor Web App (yalnızca Static SSR; interaktif bileşen yok). Sayfalar: `/` (kütüphaneler + ekleme formu), `/libraries/{id}` (klasörler, durum, son işler, tara, klasör ekle, içerik ızgarası), `/items/{id}` (`<video>` + teknik bilgiler), `/not-found`.
- ~~Açık iş (ADR-0027)~~: İB 4.6'da kapatıldı; iskelet sayfalar silindi.
- Application: `LibraryService` (oluştur, klasör ekle, tara; ad benzersizliği TextFolding ile), `MediaQueries`, `StreamableFiles`.
- `/api/stream/{fileId}`: Range (206), ETag, çevrimdışı kaynak 409, bilinmeyen/silinmiş/reparse point/klasör dışı 404. Mutlak dosya yolu sayfalara yazılmaz.
- Bootstrap 5.3.9 dist yerel olarak `wwwroot/lib/` altında (kullanıcı onayıyla indirildi, SHA-256 kayıtlı). `MapStaticAssets` ile parmak izli URL.
- `AddWebEncoders(UnicodeRanges.All)`: Türkçe karakterler HTML'de `&#x131;` yerine doğrudan yazılır (HTML'e duyarlı karakterler yine kaçışlanır).
- Form gönderimleri antiforgery ile korunur; token'sız POST 400 (testle doğrulandı).
- Ürün adı yapılandırmadan: `MediaManager:ProductName`.
- **Gerçek uygulama doğrulaması:** Formdan "Test Videoları" kütüphanesi (`TestVideo/`) eklendi → tarama, analiz ve kapak 15 sn'de tamamlandı → 10 kart, 10 poster; detay sayfasında akış bilgileri; Range isteği `206 bytes 0-1023/153057147`. Bu kütüphane geliştirme veritabanında (`C:\ProgramData\MediaManager-Dev`) duruyor, İB 3.5'te kullanılacak.
- Bilinen sınırlama: MKV ve tarayıcının desteklemediği codec'ler `<video>` ile oynatılamayabilir; Direct Stream/Transcode Phase 7'de.

### İB 3.5 notları

- Kurallar Domain'de: `UserItemData.ReportProgress` + `WatchThresholds` (0 < devam < tamamlandı ≤ 1). %5 altı ilerlemeyi siler; %5–90 konumu kaydeder; ≥ %90 izlendi, konum sıfır, oynatma sayısı yalnızca geçişte bir kez artar (tekrar izleme yeniden sayar).
- `PlaybackProgressService`: süre veritabanından (analiz edilmemiş dosyada rapor yok sayılır); kullanıcıya özel durum; "Devam Et" en fazla 20 öğe, en son izlenen önce (filtreli index).
- `/api/progress`: `X-MM-Request: 1` zorunlu (S10), geçersiz konum 400, bilinmeyen dosya 404, başarı 204.
- `player-progress.js`: kaldığı yerden başlatma, 10 sn'de bir / duraklatma / bitiş / `pagehide` (fetch keepalive) raporu; Blazor `enhancedload` ile yeniden bağlanır.
- Ana sayfa "Devam Et" şeridi (thumb + ilerleme çubuğu; genişlik çalışma zamanı değeri), detay sayfasında "İzlendi" ve "Kaldığın yer".
- **Geçici (İB 5.3'te kaldırılacak):** `LocalDevelopmentUser` (sabit kimlik `019a0000-0000-7000-8000-000000000001`). Bu kimliğe yazılmış izleme verisi İB 5.3'te ilk SuperAdmin'e aktarılacak.
- Tekrar izleme yarıdayken öğe "Devam Et"te görünmez (filtre `IsPlayed = 0`); detay sayfası yine kaldığı yerden başlatır. Davranış Phase 7'de oynatıcıyla birlikte gözden geçirilebilir.
- **Bulunan ve düzeltilen hata:** Geçici kare dosyası virüs tarayıcısı kilidi nedeniyle silinemeyip `Cache\tmp`'de kalabiliyordu ve koddaki "başlangıçta temizlenir" yorumu gerçekte uygulanmamıştı. Silme yeniden deneniyor; `TemporaryDirectoryJanitor` başlangıçta `Cache\tmp`'yi temizliyor (testli).
- Yapılandırma: `MediaManager:Playback:{ResumeMinimumPercent, CompletedPercent}` (geçersiz değerde uygulama açılmaz).
- Gerçek uygulama: TestVideo'dan bir öğeye %45 ilerleme → "Devam Et"te göründü, detayda `data-mm-resume="100"`; başlıksız POST 403.

## Phase 3 kabul kriterleri (Roadmap.md §2)

| # | Kriter | Sonuç | Kanıt |
|---|---|---|---|
| 1 | `TestVideo/` kütüphane olarak eklenip tarandığında bütün videolar listelenir | ✔ | Gerçek uygulama: form ile eklendi, 10/10 öğe (İB 3.4) |
| 2 | 1. dakikadan (kısa videoda %10) kapak; siyah kare seçilmez | ✔ | `FfmpegFrameSourceTests` (gerçek FFmpeg, siyah giriş), `FrameSelectionPolicyTests`, `ArtworkServiceTests`; TestVideo kontak sayfası |
| 3 | H.264/AAC MP4 tarayıcıda oynatılır ve sarılabilir (Range) | ✔ | Kullanıcı tarayıcıda doğruladı (2026-11-29);  `SkeletonUiTests` (206, Content-Range), gerçek dosyada `206 bytes 0-1023/153057147` |
| 4 | %5 / %90 kuralları; kaldığı yerden devam | ✔ | Kullanıcı tarayıcıda doğruladı (2026-11-29);  `UserItemDataTests`, `PlaybackProgressServiceTests`, `ProgressApiTests`; gerçek uygulamada API ile |
| 5 | Path traversal (`..`, mutlak yol, junction) | ✔ | `MediaItemAndFileTests`, `ResolveFullPathTests`, `LocalMediaFileSystemTests` (gerçek junction), `StreamableFilesTests`, `ImageEndpointTests` |
| 6 | Bozuk dosya tarama işini düşürmez; ScanIssue kaydı oluşur | ◐ | İşi düşürmüyor ✔ (`ScanPipelineTests`); hata `MediaFile.ProbeError`'a yazılıyor. **ScanIssue tablosu İB 6.3'e kaldı** (sapma) → İB 6.3a'da tamamlandı (okunamayan dosya `Unreadable`, geçersiz yol `InvalidPath`) |
| 7 | Yalnızca localhost'tan erişilebilir | ✔ | `TcpPortProbeTests`, İB 2.3 çalıştırma doğrulaması |

**Karar (2026-11-29):** Phase 3 kabul edildi. Madde 6'daki ScanIssue kaydı İB 6.3'te yapılacak.

---

## Phase 4 iş birimleri

**Karar (2026-11-29):** Uygulama sırası 4.0 → 4.1 → 4.4 → 4.2 → 4.3 → 4.5 → 4.6. Kabuk metinleri için yeni bir sabit metin istisnası açmak yerine yerelleştirme altyapısı öne alındı (kullanıcı onayı; Roadmap.md'ye işlendi).

| İB | İçerik | Durum |
|---|---|---|
| 4.0 | "Gece Seansı" tasarım maketi (docs/design/) — onay kapısı | ✔ Maket onaylandı (D1–D9, ADR-0028) |
| 4.1 | Sass hattı, Bootstrap 5.3.9 Sass kaynakları, Bootstrap Icons, Inter | ✔ (cd00140) |
| 4.2 | Kabuk: sidebar, üst bar, mobil navigasyon | ✔ (b0fe3a5) |
| 4.3 | Tema: dark/light/sistem, yanıp sönme yok | ✔ (ca9b94e, ADR-0030) |
| 4.4 | Yerelleştirme altyapısı (tr, en, de) — **4.2'den önce yapıldı** | ✔ (59c7ce3, ADR-0029) |
| 4.5 | Ortak bileşenler, hata sayfaları | ✔ (24ed9c9) |
| 4.6 | Phase 3 sayfalarının yeni tasarımla yeniden yazılması (ADR-0027 kapanır) | ✔ (ADR-0031) |

### İB 4.1 notları

- Kullanıcı Bootstrap 5.3.9 Sass kaynakları, Bootstrap Icons ve Inter'in indirilmesini onayladı (2026-11-29). İndirilen arşivlerin SHA-256 değerleri Third-Party-Licenses.md'de.
- Sass derleme:
  - Derleyici: AspNetCore.SassCompiler 1.108.1. Paket yalnızca derleme zamanında kullanılır; dart-sass ve `.scss` dosyaları yayına girmez (Release publish ile doğrulandı).
  - Kaynak `Styles/app.scss`, çıktı `wwwroot/css/app.css`. Çıktı sıkıştırılmıştır (244 KB, Brotli ile 28 KB) ve git'e girmez.
  - Sass kodumuzdaki uyarılar MSBuild uyarısı, hatalar build hatası olarak görünür (denendi).
- **Bulunan ve düzeltilen sorun:** Debug ve Release için ayrı argümanlar tanımlıydı. İkisi aynı dosyaya yazdığından ve dart-sass `--update` güncel dosyayı yeniden derlemediğinden, Release yayınına Debug'un açık (expanded) CSS'i gidiyordu. Çözüm tek argüman setiydi.
- Tema katmanı:
  - `_tokens.scss`: tasarım belirteçleri (D1).
  - `_bootstrap-overrides.scss`: dark ve light tema için Bootstrap değişkenleri.
  - `theme/*`: onaylı maketteki sınıfların taşınmış hali. Kart ikonları SVG yerine `.bi` ile; `--mm-buffered` eklendi; `prefers-reduced-motion` destekleniyor.
- Derlenmiş Bootstrap CSS kaldırıldı; bundle JS duruyor. `App.razor` artık `css/app.css` ve yerel Bootstrap Icons CSS'ini yüklüyor.
- Skeleton "Devam Et" çubuğu `style="width:…"` yerine `.mm-resume-bar` + `--mm-progress` kullanıyor.
- Yeni testler:
  - `FrontendRulesTests` (5): tema dışında CSS yok, `.scss` yalnızca `Styles/` altında, `<style>` yok, `style` attribute'u yalnızca `--mm-*`, harici kaynak yok.
  - `ThemeAssetsTests` (3): `app.css` sunuluyor, belirteçler ve tema sınıfları içinde; `app.css` ile ikon CSS'indeki her `url()` yereldir ve 200 döner.
- Gerçek uygulama: ana sayfa yeni temayla açıldı (Inter, palet, kehribar düğme ve ilerleme çubuğu).
- Kabuk, sidebar ve ikonlu gezinme İB 4.2'de gelecek.

### İB 4.4 notları

- Altyapı (ADR-0029):
  - `AddLocalization` ve `RequestLocalizationOptions` kullanılır; kültürler `tr-TR` (varsayılan), `en-US`, `de-DE`.
  - Tek kültür sağlayıcısı çerezdir. `Accept-Language` bilinçli olarak kullanılmaz: tarayıcı Almanca olsa da arayüz Türkçe açılır (testli).
  - `Content-Language` başlığı ve `<html lang>` isteğin kültürünü yansıtır.
- Kaynaklar:
  - `Resources/UiText` işaret sınıfı; `UiText.resx` (Türkçe nötr), `.en.resx`, `.de.resx`.
  - Uydu derlemeler `en/` ve `de/` olarak derleme ve yayın çıktısında yer alıyor (Release publish ile doğrulandı).
- `POST /culture`:
  - Antiforgery otomatik uygulanıyor; token'sız istek 400.
  - Desteklenmeyen kültür 400 döner ve çerez yazılmaz.
  - Çerez bir yıl geçerli, HttpOnly ve SameSite=Lax.
  - Dış veya protokolsüz dönüş adresleri (`https://…`, `//…`, `/…`, `javascript:`) `/` adresine yönlenir.
- `LanguagePicker`: üst çubukta Bootstrap dropdown içinde form. Diller kendi adlarıyla görünür (Türkçe, English, Deutsch). İB 4.2'de kabuğa taşınacak.
- `DisplayFormat` (boyut, süre, tarih) iskelet sayfalardaki `SkeletonFormat` biçimlendirmelerinin yerini aldı. `SkeletonFormat`'ta yalnızca geçici sabit metinler kaldı (ADR-0027, İB 4.6).
- Test yardımcısı: `HtmlForms.PostAsync` sayfadaki antiforgery token'ı ile başka bir uca form gönderir.
- Yeni testler (+30): `LocalizationTests` (14), `DisplayFormatTests` (10), `ResourceFilesTests` (6; anahtar eşliği, boş değer, yetim çeviri, derlenmiş kaynakların her dilde okunması).
- Test sonucu: 445 test; 444 başarılı, 1 atlandı (isteğe bağlı TestVideo testi); 0 uyarı.
- Gerçek uygulama: varsayılan `Content-Language: tr-TR`; `en-US` çereziyle `<html lang="en">` ve "Choose language".

### İB 4.2 notları

- Kabuk (`MainLayout`, D4):
  - Masaüstünde sol menü: marka, Ana sayfa, kütüphaneler (türe göre ikon) ve menüyü daraltma düğmesi.
  - Üst çubuk: mobilde marka, sağda dil seçici.
  - 992 px altında alt gezinme: Ana sayfa ve Kütüphaneler. Kütüphaneler düğmesi offcanvas panel açar.
  - Bütün metinler `UiText` kaynağından gelir (tr/en/de). Yeni anahtarlar: `Nav.*`, `Shell.*`, `Common.Close`.
- Menüde yalnızca çalışan sayfalar var. Arama (Phase 9), profil (Phase 5) ve yönetim (Phase 10) bağlantıları özellikleriyle birlikte eklenecek; boş yer tutucu bağlantı yok.
- Menüyü daraltma:
  - Durum `mm.sidebar` çerezinde; sunucu ilk çizimde verir.
  - `wwwroot/js/shell.js` (vanilla, olay yetkilendirmesi) sınıfı, `aria-expanded`, etiketi ve çerezi günceller.
  - Daraltılmış menüde etiketler görsel olarak gizlenir ama ekran okuyucuya açık kalır; bağlantılarda `title` vardır.
- Application: `LibraryService.ListLinksAsync` her sayfada çağrıldığı için klasör ve sayım yüklemeyen hafif bir sorgu.
- **Bulunan ve düzeltilen hata:**
  - `MediaLibrary.Name` sütununda Türkçe collation yoktu. Kütüphaneler ikili sırada listeleniyordu (ör. "Videolar", "Çizgi Filmler"den önce).
  - Düzeltme: `COLLATE MM_TR` (ADR-0021 ile uyumlu), migration `P4_2_LibraryNameCollation`. Database-Design güncellendi.
  - Geliştirme veritabanına yedek alınarak uygulandı.
- **Bulunan ve düzeltilen erişilebilirlik sorunları:**
  - "İçeriğe atla" Blazor tarafından yakalanıyor, sayfa kaydırılıyor ama odak taşınmıyordu. Artık tarayıcının yerel fragment gezinmesine bırakılıyor; odak `main` öğesine geçiyor.
  - Dropdown'da etkin öğe kehribar zemin üzerinde beyaz metinle gösteriliyordu (yaklaşık 1,9:1). `$component-active-color` artık koyu mürekkep rengi.
- Gerçek tarayıcı doğrulaması (headless Edge, DevTools protokolü üzerinden; betik scratchpad'te, depoya girmedi):
  - Daralt tıklaması sınıfı ve çerezi ayarlıyor. Yeniden yüklemede ve enhanced navigation sonrasında durum korunuyor; genişletince çerez siliniyor.
  - İlk Tab "İçeriğe atla"ya gidiyor; Enter ile odak `main-content` öğesine geçiyor.
  - Dil dropdown'u açılıyor.
  - Ekran görüntüleri: masaüstü 1400 px (açık ve daraltılmış menü), 600 px (alt gezinme).
- **Açık kontrol:** 375 px mobil görünüm headless Edge'in en küçük pencere sınırı nedeniyle doğrulanamadı. Gerçek telefonda veya tarayıcının cihaz öykünmesinde kontrol edilmeli (Phase 4 kabul kriteri).
- Yeni testler (+9):
  - `ShellTests` (8): kabuk parçaları, iki menüde etkin kütüphane, ana sayfa etkinliği, "İçeriğe atla" adresi ve konumu, çerezden menü durumu, Almanca metinler, XSS.
  - `LibraryServiceTests` (1): Türkçe sıralama.
- Test sonucu: 454 test; 453 başarılı, 1 atlandı; 0 uyarı.

### İB 4.3 notları

- Tema tercihi (ADR-0030):
  - Değerler `dark` (varsayılan), `light`, `system`; `mm.theme` çerezinde (HttpOnly, Lax, 1 yıl).
  - Koyu ve açık tema sunucuda `data-bs-theme` ile çizilir; sistem modu `wwwroot/js/theme-init.js` ile çözülür (head içinde, eşzamanlı, stil dosyalarından önce).
  - `POST /theme` ve `ThemePicker` bileşeni üst çubukta.
  - Çerez yazma ve dönüş adresi denetimi `PreferenceCookies` içinde ortak; `CultureEndpoints` buna taşındı.
- Tercih Phase 5'te kullanıcı hesabına (Preferences) yazılacak; çerez oturum açmamış istemci için kalır.
- **Erişilebilirlik düzeltmesi (ADR-0028 Ek):** Onaylı açık tema değerlerinin dört kullanımı AA'yı karşılamıyordu (betikle ölçüldü):
  - Kehribar düğmede beyaz metin 2,95:1 → koyu mürekkep, 6,2:1.
  - Kehribarın metin olarak kullanımı 1,7–2,7:1 → yeni `--mm-accent-text` `#8F5F00`, 5,0:1.
  - Bağlantı rengi 4,4:1 → `#2A62C0`, 5,3:1.
  - Koyu temadaki bütün çiftler AA'yı geçiyor. Sahne alanları (hero, detay, oynatıcı) açık temada da parlak kehribarı korur.
- Gerçek tarayıcı doğrulaması (headless Edge, DevTools protokolü):
  - Açık tema çiziliyor.
  - Sistem modu + işletim sistemi açık tema: belge `interactive` durumuna geldiğinde `data-bs-theme=light` zaten uygulanmış, yani ilk boyamadan önce.
  - Enhanced navigation sonrasında değer korunuyor; işletim sistemi tercihi değişince anında koyuya geçiyor.
  - Seçiciden koyu tema seçimi form ile çalışıyor.
  - Ekran görüntüleri: açık tema ana sayfa ve kütüphane, 1400 px.
- Yeni testler: `ThemeTests` (13).
- Test sonucu: 467 test; 466 başarılı, 1 atlandı; 0 uyarı.

### İB 4.5 notları

- Ortak bileşenler (`Components/Shared`):
  - `MediaTile`: poster, yatay veya kare kart; görsel ya da ikonlu zemin, ilerleme, oynat simgesi, çevrimdışı durumu.
  - `Shelf` (scroll-snap şerit) ve `CardGrid` (biçime göre otomatik sütun).
  - `ProgressBar`: `--mm-progress` değeri kültürden bağımsız yazılır. Türkçe ondalık virgülü CSS'i bozardı; testli.
  - `EmptyState`, `OfflineBadge`, `Toast`.
  - `CardShapes`: kütüphane türüne göre kart biçimi (D3).
- Bileşen adı `MediaCard` yerine `MediaTile` oldu, çünkü Application'daki `MediaCard` kaydıyla çakışıyordu.
- Bileşenler ölü kod kalmasın diye hemen kullanıldı:
  - Ana sayfa: Devam Et şeridi (16:9, ilerleme, oynat simgesi) ve kütüphane yoksa `EmptyState`.
  - Kütüphane sayfası: tür biçimli kart ızgarası (Videolar için 16:9 thumb; Phase 3'teki "2:3 kırpma fazla yakın" notu böylece giderildi), boş durum ve tarama veya klasör ekleme sonrası başarı bildirimi.
  - Sayfaların tasarımla baştan yazılması ve sabit metinlerin kaldırılması İB 4.6'da.
- **Yüklenme iskeleti (Skeleton placeholder) ertelendi:** Static SSR akış kullanmadığı için tüketicisi yok; ilk akışlı veya interaktif sayfayla eklenecek (Architecture §8.2).
- Application: `MediaCard.IsOffline` ve `ContinueWatchingItem.IsOffline`. Tanım: çevrimiçi bir klasörde mevcut dosyası yok; `FileDetails.IsAvailable` ile aynı. Kopyalardan biri erişilebilirse öğe çevrimiçi sayılır.
- Hata yönetimi:
  - `UseExceptionHandler("/error")`; `Error` sayfası yerelleştirilmiş, korelasyon kimliği gösteriliyor, yığın izi yok ve `ErrorLayout` veritabanısız.
  - Tarayıcı sayfa isteklerinde durum kodu yeniden yürütmesi var; 404 kabuk içindeki `NotFound` sayfasına gider, API yanıtları HTML'e çevrilmez.
  - Eski `Skeleton/NotFound.razor` kaldırıldı.
- **Bulunan ve düzeltilen hatalar:**
  - Minimal hosting'in örtük `UseRouting`'i en başta çalıştığı için durum kodu ve hata yeniden yürütmesi uç nokta bulamıyor, boş 404 dönüyordu. `UseRouting()` artık açıkça hata ara katmanlarından sonra.
  - `UseExceptionHandler` yanıt başlıklarını temizlediği için 500 yanıtlarında `X-Correlation-ID` kayboluyordu. Başlık artık `OnStarting` ile yeniden yazılıyor.
- Test altyapısı:
  - Bileşenler ASP.NET Core'un yerleşik `HtmlRenderer`'ı ile test ediliyor; ek paket yok.
  - `MediaManagerWebFactory.WithServices` (ConfigureTestServices) servis değiştirmeye izin veriyor; hata senaryosu bununla test edildi.
- Gerçek tarayıcı doğrulaması (headless Edge, DevTools protokolü):
  - Ana sayfa şeridi ve `--mm-progress: 47%` doğru.
  - Kütüphane ızgarası 1400 px'te 4 sütun 16:9.
  - "Şimdi tara" sonrası bildirim göründü ve 7 sn sonra kapandı.
  - Bilinmeyen adres kabuk içinde "Sayfa bulunamadı" gösterdi.
- Yeni testler (+28): `SharedComponentTests` (16), `ErrorPagesTests` (7), `MediaQueriesTests` (5).
- Test sonucu: 495 test; 494 başarılı, 1 atlandı; 0 uyarı.

### İB 4.6 notları

- Sayfalar yeniden yazıldı; `Components/Pages/Skeleton/` ve `SkeletonFormat` silindi, ADR-0027 kapandı:
  - `/` (`Pages/Home`): devam edilecek içerik varsa hero (thumb backdrop, kalan süre, ilerleme, "Devam et"), ardından "Devam Et" şeridi ve her kütüphane için son eklenenler şeridi ("Tümünü gör"). Kütüphane yoksa davet eden boş durum.
  - `/libraries` (yeni): kütüphane kartları (tür ikonu, öğe sayısı, klasör durumu noktası ve metni) ve ekleme formu. Form ana sayfadan buraya taşındı; menüye "Kütüphaneleri yönet" bağlantısı eklendi.
  - `/libraries/{id}`: başlık ve meta satırı, "Şimdi tara" ve "Yenile", tür biçimli ızgara, "Kaynaklar ve işler" (klasörler, klasör ekleme, son işler; çalışan iş için ilerleme çubuğu).
  - `/items/{id}`: koyu sahne başlık (backdrop ya da thumb, film ve dizide poster), meta (süre, tür, 1080p/4K, HDR, 5.1/7.1, izlendi), kaldığı yer ilerlemesi, Direct Play oynatıcı, teknik bilgiler.
- Metinler `MediaText` (55 anahtar), `EnumText` (48) ve `UiText` (26) kaynaklarında; üç dilde.
- Kod ve anahtar yaklaşımı (ADR-0031, kullanıcı kararı):
  - `DomainErrorCode` ve `LibraryError` eklendi.
  - `JobMessage` `ProgressText` sütununda `Tür;1;2` biçiminde saklanıyor; şema değişmedi.
  - İş hatasının ham teknik mesajı gösterilmeye devam ediyor (kullanıcı kararı).
- Form doğrulaması DataAnnotations yerine domain kurallarıyla yapılıyor; hata metni kullanıcının dilinde.
- Application: `MediaQueries.GetRecentlyAddedAsync`, `MediaDetails.ThumbVersion`, `ContinueWatchingItem.Duration`.
- **Sahne alanları:** hero ve detay başlığı `data-bs-theme="dark"` taşıyor (D5). Temaya duyarlı düğme değerleri (`.btn-glass`, `.btn-outline-primary`) artık `--mm-*` değişkenlerinden okunuyor. Açık temadaki eski `[data-bs-theme=light]` sahne istisnaları kaldırıldı; bunlar koyu sahnenin içindeki düğmeleri de yanlış etkiliyordu.
- **Bulunan ve düzeltilen tasarım sorunları** (gerçek tarayıcıda görüldü):
  - Açık temada detay başlığının yazısı gradyan üzerinde okunaksızdı. Sahne artık her temada koyu.
  - Video türü öğelerde 2:3 poster kırpması (ağız ya da yüz) gösteriliyordu. Poster artık yalnızca film ve dizide (D3).
- Yeni testler:
  - `MediaPagesTests`: ana sayfa şeridi; iş mesajlarının TR ve EN gösterimi; eski serbest metnin gizlenmesi ve ham hatanın gösterilmesi; Almanca detay sayfası ve yalnızca göreli yol; bütün sayfalarda harici kaynak yok (S5); betik içeren başlık ve dosya adlarının metin olarak görünmesi (S9).
  - `EnumDisplayTests`: her enum değerinin üç dilde metni, mesaj ve hata biçimleri, `DurationText`.
  - `JobMessageTests`; `LibraryServiceTests` (hata kodları).
  - `ResourceFilesTests.Razor_markup_has_no_hardcoded_turkish_text`.
- Gerçek tarayıcı doğrulaması (headless Edge, DevTools protokolü):
  - Ana sayfa hero ve şeritleri (TR ve EN).
  - Kütüphane ve kütüphaneler sayfaları.
  - Detay sayfası (koyu ve açık; 1080p rozeti).
  - Ekran görüntüleri 1400 px.
- Test sonucu: 525 test; 524 başarılı, 1 atlandı; 0 uyarı. Üst üste 3 çalıştırma yeşil.

## Phase 4 kabul kriterleri (Roadmap.md)

| # | Kriter | Sonuç | Kanıt |
|---|---|---|---|
| 1 | Maket onaylandı | ✔ | ADR-0028 (İB 4.0) |
| 2 | Tema katmanı dışında CSS, `<style>` veya statik `style` yok | ✔ | `FrontendRulesTests` |
| 3 | Render edilen sayfalarda harici kaynak yok (S5) | ✔ | `MediaPagesTests.Rendered_pages_reference_no_external_resources`, `ThemeAssetsTests` |
| 4 | Koyu, açık ve sistem temaları; yanıp sönme yok | ✔ | `ThemeTests`; tarayıcıda sistem teması `interactive` öncesi uygulanıyor (İB 4.3) |
| 5 | Masaüstü (≥1200), tablet (768) ve mobil (375) düzenleri | ◐ | 1400 px ve 600 px ekran görüntüleri ✔. **375 px headless Edge sınırı nedeniyle doğrulanamadı; kullanıcı telefonda veya cihaz öykünmesinde kontrol etmeli** |
| 6 | Klavye, görünür odak, axe veya Lighthouse kritik hata yok | ◐ | Klavye: İçeriğe atla, menü ve dropdown'lar tarayıcıda denendi; kontrast oranları ölçüldü (ADR-0028 Ek). **axe veya Lighthouse taraması yapılmadı (harici araç kurulmadı); kullanıcı Edge DevTools → Lighthouse ile çalıştırabilir** |
| 7 | Arayüz TR, EN, DE; koda gömülü kullanıcı metni yok | ✔ | `LocalizationTests`, `EnumDisplayTests`, `ResourceFilesTests` (Razor taraması dahil) |
| 8 | XSS: betik içeren dosya adı ve başlık metin olarak görünür (S9) | ✔ | `MediaPagesTests.Script_in_titles_and_file_names_is_rendered_as_text`, `ShellTests`, `SharedComponentTests` |

---

## Phase 5 iş birimleri

**Kararlar (2026-11-29, kullanıcı):** Yaygın parola listesi kullanılmaz; yalnızca en az 10 karakter kuralı uygulanır. Admin ve SuperAdmin için 2FA zorunluluğu ayarının varsayılanı **kapalı**dır. Architecture §5.1 ve §5.3'e işlendi.

| İB | İçerik | Durum |
|---|---|---|
| 5.1 | Identity (Guid), `ApplicationUser`, `ProtectedUserStore`, roller ve tohum, migration | ✔ (f6d1b6d, ADR-0032) |
| 5.2 | İlk kurulum sihirbazı + `SetupGateMiddleware` (yalnızca loopback) | ✔ (5be9a72) |
| 5.3a | Giriş/çıkış, kimlik çerezi, varsayılan yetkilendirme politikası, kilitleme, giriş hız sınırı; `LocalDevelopmentUser` kaldırıldı ve verisi aktarılıyor; kullanıcı yabancı anahtarları | ✔ (47b6a50) |
| 5.3b | `UserSession` + `UserDevice`, aktif oturumlar sayfası, parola değiştirme ve zorunlu parola değişikliği | ✔ (25c56c8) |
| 5.4 | `MediaAccess` (AccessibleItems), kütüphane erişimi, ebeveyn filtresi, `Administrator` policy'si, endpoint tarama testi | ✔ (b2d2ee1) |
| 5.5 | Kullanıcı yönetimi, davet kodları ve kayıt, FamilyAdmin kapsamı, admin tarafından parola sıfırlama | ✔ (2d46e1d) |
| 5.6 | TOTP 2FA (QRCoder SVG), recovery code'lar, güvenilir cihaz, yeni cihaz bildirimi, yeniden kimlik doğrulama, zorunlu 2FA ayarı, admin 2FA sıfırlama, kullanıcı silme | ✔ (a8001a0) |
| 5.7 | `reset-admin` CLI | ✔ (f795ea4) |
| 5.8 | HTTPS, yerel ağda dinleme, güvenlik başlıkları ve CSP, `X-MM-Request`; güvenlik dokümanları | ✔ (00ea7ab) |

### İB 5.1 notları

- Paket: Microsoft.AspNetCore.Identity.EntityFrameworkCore 11.0.0 (MIT; dolaylı Identity.Stores ve Identity.Core, MIT).
- `MediaDbContext`, `IdentityDbContext<ApplicationUser, IdentityRole<Guid>, Guid>` oldu. Migration `P5_1_Identity` yalnızca Identity tablolarını, indeksleri ve 5 rol tohumunu ekliyor. Geliştirme veritabanına yedek alınarak uygulandı.
- `ApplicationUser` (Infrastructure/Identity) Database-Design §3.1'deki bütün alanları taşıyor; kimlik GUID v7.
- `ProtectedUserStore` (ADR-0013):
  - Authenticator anahtarı Data Protection ile şifreleniyor (`MediaManager.Identity.AuthenticatorKey.v1`); çözülemezse "yok" sayılıyor.
  - Recovery code'lar SHA-256 ile hash'leniyor, sabit zamanlı karşılaştırılıyor ve tek kullanımlık.
- **Bulunan sorun ve karar (ADR-0032):** Identity'nin varsayılan normalleştiricisi Türkçe adlarda harf büyüklüğüne göre eşleşmeyi bozuyordu ("İlker" ve "ilker"). `TurkishLookupNormalizer` (`TextFolding`) ile düzeltildi.
- **ADR-0010 istisnası:** Identity'nin `LockoutEnd` (`DateTimeOffset`) alanı UTC `DateTime` olarak saklanıyor; model testi yalnızca bu dönüştürücüyle kabul ediyor.
- Kullanıcıya bağlı yabancı anahtarlar İB 5.3'e bırakıldı, çünkü `LocalDevelopmentUser` verisi o zaman aktarılacak.
- Henüz arayüz yok: giriş, kurulum ve kullanıcı yönetimi sonraki iş birimlerinde. Uygulama hâlâ `LocalDevelopmentUser` ile ve yalnızca loopback'te çalışıyor.
- Yeni testler: `IdentityStoreTests` (14). `MediaDbContextTests` ADR-0010 istisnasına göre güncellendi.
- Test sonucu: 539 test; 538 başarılı, 1 atlandı; 0 uyarı.

### İB 5.2 notları

- **Karar (2026-11-29, kullanıcı):** Sihirbazda veri dizinleri yalnızca gösterilir (veritabanı oradadır); FFmpeg klasörü düzenlenebilir, denetlenir, `appsettings.Local.json` dosyasına yazılır ve yeniden başlatmadan uygulanır. P0 ve Architecture §5.6'ya işlendi.
- Application:
  - `SetupService` + `SetupState` (süreç içi önbellek).
  - `IUserAccounts` ve `IFfmpegConfiguration` sözleşmeleri.
  - `AccountLimits` (ad uzunlukları ve parola uzunluğu tek yerde).
  - `AuditActions.SetupCompleted`.
  - Kurulum tek seferlik: tamamlanma kaydı veya mevcut kullanıcı varsa `AlreadyCompleted`; aynı süreçte eşzamanlı tamamlama kilitli.
- Infrastructure:
  - `UserAccounts`: Identity hata kodlarını `AccountError` değerlerine çevirir; parola loglanmaz.
  - `LocalSettingsFile`: atomik yazar, diğer ayarları korur.
  - `FfmpegConfiguration` ile `FfmpegEnvironment.ProbeAsync` ve `Reconfigure`.
- Web:
  - `SetupGateMiddleware`, `/setup` sayfası (`SetupLayout`, `SetupText` kaynakları; tr/en/de) ve `ServerDefaultCultureProvider`. Kültür sırası: çerez → sunucu varsayılanı → `tr-TR`.
  - Yeni enum metinleri: `SetupError`, `AccountError`.
- **Bulunan ve düzeltilen hatalar:**
  - **Job Object yarışı** (Phase 2'den beri vardı): Çok kısa süren süreç (`ffmpeg -version`) Job Object'e atanmadan bitebiliyor; Windows ERROR_ACCESS_DENIED döndürüyor, FFmpeg ara sıra "kullanılamıyor" görünüyordu. Bitmiş süreç artık hata sayılmıyor. Test önce hatayı yeniden üretti, sonra düzeltildi.
  - **Test altyapısı:** Paralel test sunucuları gerçek port sınamasında (11977–19977) çakışıyor, rastgele testlerde "Boş port bulunamadı" görülüyordu. Önceki oturumlardaki açıklanamayan tek seferlik hatalar da büyük olasılıkla buydu. Her test fabrikası artık işletim sisteminin verdiği boş bir portu sabitliyor. Düzeltmeden sonra 5 ardışık tam çalıştırma yeşil.
  - Blazor SSR form modeli ilk `await`'ten önce hazır değildi (500 hatası); düzeltildi.
  - Bootstrap'ın pembe `<code>` rengi (koyu yüzeyde AA altı) tema metin rengine çevrildi.
- Test fabrikası kurulumu varsayılan olarak tamamlanmış sayar; kurulum testleri `WithoutSetup()` kullanır.
- Gerçek uygulama (geçici veri kökü, geliştirme veritabanına dokunulmadı):
  - `/` → 302 `/setup`.
  - Sihirbaz çizildi (FFmpeg 9.0.2 bulundu, veri klasörleri listelendi).
  - Form gönderildi → 302 `/`; ana sayfa 200; `/setup` 404; `appsettings.Local.json` yazıldı.
- **Geliştirme veritabanı:** Kullanıcı olmadığı için uygulama açılınca artık `/setup` gelir. Kurulumda oluşturulan SuperAdmin, İB 5.3'te `LocalDevelopmentUser` verisinin aktarılacağı hesaptır.
- Yeni testler (+23):
  - `SetupServiceTests` (5), `SetupTests` (6).
  - `UserAccountsTests` (6), `LocalSettingsFileTests` (2), `FfmpegConfigurationTests` (2).
  - `WindowsJobObjectTests` (+1); `EnumDisplayTests` ve `ResourceFilesTests` (yeni kaynak).
- Test sonucu: 562 test; 561 başarılı, 1 atlandı; 0 uyarı.

### İB 5.3a notları

- **Bölme kararı:** İB 5.3 büyüklüğü nedeniyle 5.3a (giriş ve yetkilendirme) ve 5.3b (sunucu tarafı oturumlar, parola değişimi) olarak ikiye bölündü.
- Application:
  - `LoginService` (giriş, çıkış, denetim kaydı) ve `ISignInService` sözleşmesi.
  - `AppClaimTypes.DisplayName`; `AccountLimits` kilitleme değerleri.
  - `LegacyDevelopmentUser`: geçici kullanıcının izleme verisi kurulumda yeni SuperAdmin'e, başlangıçta ise (SuperAdmin varsa) mevcut SuperAdmin'e aktarılıyor.
- Infrastructure:
  - `ApplicationSignInManager` (pasif hesap giremez), `ApplicationClaimsPrincipalFactory` (görünen ad), `SignInService` (bilinmeyen kullanıcıda zamanlama eşitleme).
  - `UserAccounts.FirstInRoleAsync`.
  - Migration `P5_3_UserForeignKeys`: `UserItemData.UserId` → Cascade, `BackgroundJob.RequestedByUserId` ve `AuditLog.UserId` → SetNull. Migration dosyası elle düzenlenmedi; veri aktarımı uygulama kodunda.
- Web:
  - `AuthenticationSetup`: `__Host-mm` çerezi, varsayılan politika, 401/yönlendirme, security stamp 1 dk, giriş hız sınırı.
  - `HttpContextCurrentUser`; `/account/login` (`MinimalLayout`, `AccountText` tr/en/de); `POST /account/logout`; `UserMenu`.
  - `[AllowAnonymous]`: giriş, kurulum ve hata sayfaları, statik dosyalar, `/culture`, `/theme`. (`/health` İB 5.4'te yöneticilere kapatıldı.)
  - Oturumsuz ziyaretçi kabukta kütüphane adlarını görmez.
- **Bulunan ve düzeltilen hata:** Çıkış uç noktası form bağlamadığı için Minimal API antiforgery doğrulamasını uygulamıyordu; token'sız POST ile çıkış yapılabiliyordu. `IAntiforgery` ile açıkça doğrulanıyor (testle bulundu).
- **Henüz yok:**
  - Sunucu tarafı oturum kaydı ve tek oturum sonlandırma (İB 5.3b).
  - Parola değişimi ve `MustChangePassword` zorlaması (İB 5.3b).
  - İkinci adım (TOTP, İB 5.6). `RequiresTwoFactor` sonucu şimdilik genel "giriş tamamlanamadı" mesajı veriyor; 2FA etkinleştirilemediği için oluşmuyor.
  - Dil seçicinin tercihi hesaba kaydetmesi (profil sayfası).
- Test altyapısı:
  - Fabrika varsayılan olarak bir test kullanıcısı (SuperAdmin) oluşturuyor ve istekleri test şemasıyla onun adına doğruluyor. Giriş testleri `WithRealAuthentication()` kullanıyor.
  - İstemciler HTTPS adresli (Secure çerez); `TestDatabase.CreateUserAsync` yabancı anahtarlar için gerçek kullanıcı satırı ekliyor.
- Gerçek tarayıcı (headless Edge, geçici veri kökü):
  - `/libraries` → `/account/login?ReturnUrl=%2Flibraries`.
  - Formla giriş → `/libraries`; `__Host-mm` çerezi Secure, HttpOnly ve Strict.
  - Hem `http://localhost` hem `http://127.0.0.1` üzerinde çalışıyor.
  - Kullanıcı menüsü ve çıkış → giriş sayfası.
- Yeni testler (+16): `AuthenticationTests` (13), `SetupServiceTests` (+2, eski verinin aktarımı), `ResourceFilesTests` (+1, AccountText).
- Test sonucu: 578 test; 577 başarılı, 1 atlandı; 0 uyarı. 6 ardışık tam çalıştırma yeşil.
- **Geliştirme veritabanı:** Uygulama açılınca önce kurulum (`/setup`), sonra giriş istenir. Kurulumda oluşturulan SuperAdmin, eski izleme verisini ("Wrecking Ball" ilerlemesi) devralır.

### İB 5.3b notları

- Domain: `UserSession` (5 dk aralıklı etkinlik, 30 gün kayan süre, iptal) ve `UserDevice`. Migration `P5_3_Sessions`.
- Application:
  - `SessionService`: başlatma, cihaz eşleme, doğrulama (60 sn `IMemoryCache`), listeleme, tek oturum ve diğer oturumları kapatma, denetim kaydı.
  - `PasswordService`; `DeviceNames` (User-Agent → "Edge · Windows").
  - `ISignInService` ikiye ayrıldı: parola denetimi (`CheckPasswordAsync`) ve oturum kimlikli çerez (`SignInAsync`, `RefreshAsync`). Arada sunucu tarafı oturum oluşturuluyor.
- Infrastructure:
  - `SignInService` (`SignInWithClaimsAsync`).
  - `UserAccounts.ChangePasswordAsync` (yanlış mevcut parola `CurrentPasswordIncorrect` olur; zorunlu değişiklik bayrağı kalkar).
  - Claims factory `MustChangePassword` claim'i ekler.
- Web:
  - `OnValidatePrincipal` (stamp + oturum), `OnRefreshingPrincipal` (oturum claim'ini korur), `mm.device` çerezi.
  - `MustChangePasswordMiddleware`; `/account/sessions`, `/account/password`; kullanıcı menüsüne bağlantılar; AccountText ve EnumText metinleri.
- **Bulunan ve önlenen hata:** Security stamp yenilemesi özel claim'leri düşürüyordu; düzeltme olmadan kullanıcılar her dakika oturumdan düşerdi. Test, düzeltme kaldırılınca kırıldığı doğrulanarak eklendi.
- Phase 5 kabul kriteri 7 (tek oturum sonlandırılınca o cihaz en geç 60 sn içinde düşer) karşılanıyor: aynı süreçte hemen, önbellek nedeniyle en geç 60 sn (`SessionTests`, `SessionServiceTests`).
- Gerçek tarayıcı (headless Edge): giriş → oturumlar sayfası (1 oturum, "Edge · Windows", "Bu oturum") → parola sayfası → çıkış. `mm.device` çerezi HttpOnly.
- Yeni testler (+24): `UserSessionTests` (4), `SessionServiceTests` (6), `DeviceNamesTests` (8), `SessionTests` (6).
- Test sonucu: 602 test; 601 başarılı, 1 atlandı; 0 uyarı. 3 ardışık tam çalıştırma yeşil.

### İB 5.4 notları

- Domain:
  - `ContentRating` (Code, MinAge, SortOrder; ayrı ad sütunu yok, kod doğrudan gösterilir) ve `UserLibraryAccess`.
  - `MediaItem.ContentRatingId`, `MediaLibrary.DefaultContentRatingId`.
  - Migration `P5_4_Access`: 0+, 7+, 13+, 16+, 18+ sabit kimliklerle tohumlanır. Migration elle düzenlenmedi.
- Application:
  - `Security/MediaAccess`: `ItemsAsync` (AccessibleItems), `LibrariesAsync`, `GetContextAsync`. Bağlam kullanıcı başına 60 sn önbellekte; hesap yok veya pasifse hiçbir içerik görünmez.
  - `IUserAccounts.GetAccessProfileAsync`.
  - `LibraryService`, `MediaQueries`, `StreamableFiles`, `ArtworkQueries` ve `PlaybackProgressService` (ilerleme bildirimi ve "Devam Et") erişim filtresinden geçer.
  - Kütüphane oluşturma, klasör ekleme ve tarama yalnızca yöneticilere açık (`LibraryError.Forbidden`). `StartScanAsync` yerine `ScanAsync` (`OperationResult`).
  - Klasör yolları ve iş geçmişi yönetici olmayanlara gönderilmez (`LibraryDetails.CanManage`).
- Web:
  - `Administrator` policy'si (SuperAdmin, Admin); `/health` yalnızca bununla açılır.
  - Kütüphane sayfaları: yönetim bölümü, tarama düğmesi ve oluşturma formu yalnızca yöneticilere görünür. Erişimi olmayan kullanıcıya boş durum gösterilir.
  - Yeni metinler (tr/en/de): `LibraryError.Forbidden`, `Libraries.None.*`.
- **Karar (gerekçeli):**
  - Rol tabanlı tek policy `Administrator`'dır. İçerik erişimi sorgu düzeyinde uygulandığı için resource handler gerekmedi.
  - `ManageLibraries` gibi ek policy'ler, yönetim sayfaları geldiğinde (İB 5.5, Phase 10) eklenecek.
  - ADR-0015'e "Uygulama" bölümü eklendi.
- Test altyapısı:
  - `TestAccess` (Testing): servis testleri için `MediaAccess`.
  - Fabrika: `CreateUserAsync` (rol, yaş sınırı, kütüphane erişimi), `CreateLibraryAsync` ve `X-Test-User` başlığı. Test şeması rolleri veritabanından okur.
- Phase 5 kabul kriteri 4 (endpoint tarama testi) karşılanıyor. `AccessControlTests`:
  - Anonim rotalar sabit listeyle karşılaştırılır; korumalı her rota oturumsuz çağrılınca reddedilir.
  - Kimlikli her rota içerik rotaları listesinde olmalıdır. Bunlar erişimsiz kullanıcı (404) ve 13 yaş sınırlı Child (7+, 13+ açılır; 16+, 18+ 404) ile çağrılır.
  - Mutasyon kontrolü: kütüphane filtresi devre dışı bırakılınca test kırılıyor.
- Yeni testler (+20): `MediaAccessTests` (11), `AccessControlTests` (10 olgu); 1 eski test yeni fabrika yardımcısına taşındı.
- Gerçek tarayıcı (headless Edge, `dotnet publish` çıktısı):
  - Kurulum → giriş → kütüphane oluşturma → yönetim bölümü ve tarama → `/health` (yönetici: Healthy; oturumsuz: giriş sayfasına yönlendirme).
  - Yönetici olmayan görünüm henüz tarayıcıda denenemedi: kullanıcı oluşturma arayüzü İB 5.5'te. Bu görünüm, sunulan HTML üzerinden `AccessControlTests` ile doğrulanıyor.
- **Not (geliştirme):** Derleme çıktısı `--no-launch-profile` ile (Production) çalıştırılırsa CSS boş gelir ve `blazor.web.js` 500 döner. Sıkıştırılmış ve framework varlıkları yalnızca publish çıktısında bulunur. Yayımlanmış uygulamada sorun yoktur (doğrulandı); bu bir hata değildir.
- Test sonucu: 622 test; 621 başarılı, 1 atlandı; 0 uyarı. 2 ardışık tam çalıştırma yeşil.

### İB 5.5 notları

- **Kararlar (2026-11-30, kullanıcı):**
  - İB tek parça yapıldı (bölünmedi).
  - Kullanıcı silme, yeniden kimlik doğrulamayla birlikte İB 5.6'ya kaldı. 5.5'te hesaplar pasifleştirilir.
  - Kullanıcı oluşturma ve parola sıfırlamada geçici parolayı sistem üretir; yönetici parola yazmaz.
  - P0 §5, Roadmap (5.6) ve Architecture §5.6'ya işlendi.
- Domain: `Invitation` (tek kullanımlık, 7 gün; kütüphaneler JSON sütununda; ebeveyn kontrolü de davette taşınır). Migration `P5_5_Invitations`; elle düzenlenmedi.
- Application (`Users/`):
  - `UserManagementPolicy`: yetki tablosu (K2) saf kurallar olarak.
  - `UserManagementService`: listeleme, oluşturma, düzenleme, pasifleştirme, parola sıfırlama.
  - `InvitationService`: oluşturma, listeleme, iptal, kayıt.
  - `SecretCodes`: davet kodu (`ABCD-EFGH-JKLM`, SHA-256 özeti) ve 16 karakterlik geçici parola.
  - `SessionService.RevokeAllAsync`, `MediaAccess.Invalidate`, yeni denetim eylemleri (`user.*`, `invitation.*`).
- Infrastructure: `IUserAccounts` yeni üyeler: `ListAsync`, `FindAsync`, `UpdateAsync`, `SetTemporaryPasswordAsync`, `DeleteAsync` (yalnızca davetle kaydın geri alınması için).
- Web:
  - `ManageUsers` policy'si.
  - Sayfalar: `/admin/users`, `/admin/users/new`, `/admin/users/{id}`, `/admin/invitations`, `/account/register` (oturumsuz, hız sınırlı).
  - Kullanıcı menüsünde "Kullanıcılar"; giriş sayfasında davet bağlantısı.
  - 403 için ayrı hata metni.
  - "Kütüphaneleri yönet" bağlantısı ve ana sayfadaki "Kütüphane ekle" eylemi yalnızca yöneticilere.
  - Yeni `UsersText` kaynağı (tr/en/de).
- **Kararlar (gerekçeli):**
  - "Son SuperAdmin" denetimi eklenmedi. Kimse kendi hesabını yönetim ekranından değiştiremediği için en az bir etkin SuperAdmin her zaman kalır; denetim hiç tetiklenemeyecek ölü kod olurdu. Silme gelince (5.6) yeniden ele alınacak.
  - Davet, Database-Design'daki alanlara ek olarak ebeveyn kontrolü (yaş sınırı, derecesizleri gizle) taşır. Aksi halde davetle açılan Child hesabı ilk anda sınırsız olurdu. Database-Design'a işlendi.
  - 2FA sıfırlama 2FA ile birlikte İB 5.6'da gelecek.
- Phase 5 kabul kriteri 5 (FamilyAdmin yetki tablosu testleri):
  - Kullanıcı oluşturma ve davet, parola sıfırlama, kütüphane erişimi ve ebeveyn kontrolü satırları test ediliyor (`UserManagementPolicyTests`, `UserManagementTests`, `InvitationTests`).
  - Metadata (Phase 6), izleme geçmişi ve transcoding (Phase 7) ile sunucu ayarları (Phase 10) satırları o özelliklerle birlikte test edilecek.
- Gerçek tarayıcı (headless Edge, Development):
  - Kurulum → iki kütüphane → Child oluşturma (geçici parola gösterildi) → kullanıcı listesi.
  - Davet oluşturma (kod gösterildi, bekleyenlerde göründü) → çıkış → küçük harfle kodla kayıt.
  - Yeni kullanıcı yalnızca davetteki kütüphaneyi görüyor; kullanıcı yönetimi bağlantısı yok; `/admin/users` "Bu sayfaya erişiminiz yok" gösteriyor.
  - Geçici parolalı Child girişte `/account/password`'a yönlendirildi.
- Yeni testler (+55):
  - Domain: `InvitationTests` (4).
  - Application: `UserManagementPolicyTests`, `SecretCodesTests`.
  - Infrastructure: `UserAccountsTests` (+4).
  - Web: `UserManagementTests` (9), `InvitationTests` (5).
  - Endpoint taraması: yeni anonim rota (`/account/register`) ve kimlikli yönetim rotası listeye eklendi.
- Mutasyon kontrolü: FamilyAdmin kütüphane süzgeci kaldırılınca test kırılıyor.
- Test sonucu: 677 test; 676 başarılı, 1 atlandı; 0 uyarı. 2 ardışık tam çalıştırma yeşil.

### İB 5.6 notları

- **Kararlar (2026-11-30, kullanıcı):**
  - İB tek parça yapıldı.
  - Yeni cihaz bildirimi: kayıt şimdi yazılır, bildirim zili İB 9.3'te; "Oturumlarım"da son 30 günün yeni cihazları rozetli.
  - "Yöneticiler için 2FA zorunlu" ayarı Phase 10'a kadar kullanıcılar sayfasında, yalnızca SuperAdmin'e görünür.
  - Architecture §5.3–5.4'e işlendi.
- Paket: **QRCoder 1.9.0** (MIT, Tur 2'de onaylı; Infrastructure). Dolaylı olarak System.Drawing.Common 6.0.0 (MIT) gelir; SVG üretiminde kullanılmaz. `Third-Party-Licenses.md`'ye işlendi.
- Domain: `Notification`. Migration `P5_6_Notifications`; elle düzenlenmedi.
- Application:
  - `TwoFactorService`: kurulum (QR + 4'lü gruplanmış anahtar), etkinleştirme + 10 kurtarma kodu, kodları yenileme, kapatma, güvenilir cihazları unutma.
  - `LoginService`: iki adımlı giriş, `ReauthenticateAsync`.
  - `RecentAuthentication` (10 dk).
  - `SecuritySettings` (zorunlu 2FA ayarı, önbellekli).
  - `UserManagementService.ResetTwoFactorAsync` ve `DeleteAsync`.
  - `SessionService`: yeni cihaz bildirimi ve `IsNewDevice`.
  - Sözleşmeler: `ITwoFactorAccounts`, `IQrCodes`; `ISignInService` genişledi.
- Infrastructure:
  - `SignInService`: ikinci adım, güvenilir cihaz, yeniden kimlik doğrulama, `mm:auth_time`.
  - `TwoFactorAccounts`, `QrCodes`; authenticator token provider.
  - Claims factory `mm:2fa` ekler.
- Web:
  - Sayfalar: `/account/login/2fa` (oturumsuz, hız sınırlı), `/account/reauth`, `/account/two-factor`.
  - `RequireTwoFactorMiddleware`; `Reauthentication` kapısı (parola, 2FA, silme).
  - 2FA çerezleri `__Host-` önekli, HttpOnly, Secure, SameSite=Strict.
  - Kullanıcılar sayfasında 2FA sütunu ve güvenlik ayarı; düzenleme sayfasında 2FA sıfırlama ve hesap silme (onay kutusu + yeniden kimlik doğrulama).
  - Menüde "İki adımlı doğrulama"; `.mm-qr` ve `.mm-recovery-codes` tema sınıfları; yeni metinler (tr/en/de). Kullanılmayan `Login.Incomplete` metni kaldırıldı.
- **Bulunan ve düzeltilen hatalar:**
  - "Güvenilir cihazları unut" yalnızca stamp'i yeniliyordu. Identity güvenilir cihaz çerezini dakikada bir denetlediği için bu tarayıcı güvenilir kalıyordu; artık bu tarayıcının çerezi hemen siliniyor (testle bulundu).
  - Silme sonrası `?deleted=1` bağlantısı bool olarak çözülemeyip 500 veriyordu; parametre artık metin olarak okunuyor.
- **Kapsam dışı (bilinçli):**
  - Kullanıcının kendi hesabını silmesi ve kişisel veri dışa aktarımı (P0 §5) profil sayfasıyla birlikte gelecek; burada yalnızca yönetici silmesi var.
  - TOTP kodunun aynı pencerede tekrar kullanımı engellenmiyor (Identity varsayılanı); kilitleme ve hız sınırı var.
- Phase 5 kabul kriterleri:
  - 2: authenticator anahtarı şifreli, kurtarma kodları hash'li (İB 5.1 testleri + bu İB'deki kullanım testleri).
  - 6: 5 hatalı 2FA kodu kilitleme; hız sınırı 2FA ve yeniden doğrulama formlarını da kapsıyor.
  - **3 (gerçek telefonla QR kurulumu) kullanıcı testi bekliyor.**
- Gerçek tarayıcı (headless Edge, Development):
  - Kurulum → giriş → 2FA sayfası (QR ve anahtar) → script'te hesaplanan TOTP ile etkinleştirme (10 kurtarma kodu) → çıkış.
  - Giriş → `/account/login/2fa` → TOTP → ana sayfa; kullanıcılar listesinde 2FA "Açık".
- Mutasyon kontrolü: yeniden kimlik doğrulama kapısı devre dışı bırakılınca iki test kırılıyor.
- Yeni testler (+27):
  - Domain: `NotificationTests` (2).
  - Application: `TwoFactorRulesTests`, `SessionServiceTests` (+2).
  - Infrastructure: `TwoFactorAccountsTests` (4).
  - Web: `TwoFactorTests` (8).
  - Test yardımcısı `Totp` (RFC 6238).
- Test sonucu: 704 test; 703 başarılı, 1 atlandı; 0 uyarı. 2 ardışık tam çalıştırma yeşil.

### İB 5.7 notları

- `MediaManager.exe reset-admin --user <ad> | --list` (Architecture §5.7):
  - Web host'u başlatmaz; minimal host yalnızca veritabanı, Data Protection ve Identity içerir.
  - Windows yönetici yetkisi yoksa çıkış kodu 2.
  - Veritabanı yoksa veya şeması eskiyse hiçbir şeyi değiştirmez (çıkış kodu 1).
- Yaptıkları: 16 karakterlik geçici parola (yalnızca konsola), zorunlu parola değişikliği, 2FA kapatma (anahtar ve kodlar silinir), kilidi kaldırma, security stamp yenileme, bütün oturumları iptal, denetim kaydı (`cli.reset_admin`, `Cli`). Yalnızca SuperAdmin hesapları için.
- Infrastructure:
  - `AddMediaManagerAccountStore` ayrıldı; web uygulaması da kullanıyor.
  - `DatabaseMigrator.IsCurrentAsync` eklendi.
  - `IUserAccounts.FindByUserNameAsync` (Türkçe katlamalı normalleştirme).
- Konsol çıktısı UTF-8; metinler `CliText` (tr/en/de). Usage satırında ürün adı değil, çalışan dosyanın adı gösterilir.
- Doküman: yeni `docs/Installation.md`, "Yönetici hesabı kurtarma" bölümü (P0 §5). Diğer kurulum bölümleri Phase 11'de.
- Phase 5 kabul kriteri 8 karşılanıyor (`AdminRecoveryCommandTests`). Araç, çalışan bir test sunucusunun veritabanında, sunucu açıkken çalıştırılıyor.
- Gerçek yürütme (bu ortamda yükseltilmemiş kabuk):
  - `reset-admin --list` çıkış kodu 2 ve Türkçe mesaj doğru.
  - Hatalı kullanım çıkış kodu 1.
  - UTF-8 düzeltmesinden önce Türkçe karakterler OEM kod sayfasında bozuluyordu.
  - Yükseltilmiş kabukta gerçek sıfırlama, geliştirme veritabanındaki hesabı değiştireceği için yapılmadı; otomatik testler geçici veritabanlarında çalışıyor.
- Yeni testler (+12): `AdminRecoveryCommandTests` (11: argüman ayrıştırma 7 olgu, yetki, eksik veritabanı, tam sıfırlama, yalnızca SuperAdmin ve liste) ve kaynak dosyası tamlık testinin yeni `CliText` olgusu.
- Test sonucu: 716 test; 715 başarılı, 1 atlandı; 0 uyarı. 2 ardışık tam çalıştırma yeşil.

### İB 5.8 notları

- **Kararlar (2026-11-30, kullanıcı):**
  - HTTPS için yerel kök CA + otomatik yenilenen sunucu sertifikası (iOS 825 gün sınırı ve IP değişimi nedeniyle). ADR-0025'e güncelleme olarak işlendi.
  - Yerel ağda dinleme üretimde açık, Development'ta kapalı (`MediaManager:Network:ListenOnLocalNetwork`).
- Infrastructure:
  - `CertificateFactory`: CA, sunucu sertifikası, yenileme kuralı, zincir doğrulaması.
  - `ServerCertificates`: `Data\cert\` altında PFX; parolalar Data Protection ile şifreli. Okunamazsa yeniden üretilir.
- Web:
  - Kestrel yalnızca HTTPS dinler. Sertifika Kestrel başlarken yüklenir; bellekte çalışan test sunucusu sertifika üretmez.
  - `GET /certificate` (oturumsuz): kök sertifikanın açık anahtarı.
  - `SecurityHeadersMiddleware`: CSP yalnızca `self` (istisnalar: `img-src data:` Bootstrap simgeleri için, `media-src`/`worker-src blob:` oynatıcı için). Ek olarak nosniff, `X-Frame-Options: DENY`, `Referrer-Policy`, `Permissions-Policy`, COOP/CORP. HSTS bilerek yok.
  - `ClientRequestHeader.RequireClientHeader()`: `/api` altındaki durum değiştiren uçlar için ortak `X-MM-Request` filtresi ve işareti.
  - İlerleme çubuğu `style` özniteliği yerine `.mm-fill-N` sınıflarını kullanıyor (CSP satır içi stile izin vermiyor). CLAUDE.md §6'ya not düşüldü.
- Dokümanlar:
  - Yeni `docs/Security.md` (önlemler ve doğrulamaları).
  - `Installation.md`: cihazlardan bağlanma ve sertifikaya güvenme (Windows, Android, iOS).
  - `Development-Guide.md`: HTTPS adresi, CSP kuralı, yerel ağdan deneme.
  - Architecture §5.2, §7 ve §11 güncellendi.
- Gerçek çalıştırma (Development, `https://127.0.0.1`):
  - HTTPS 200, HTTP bağlantısı reddedildi. Bütün güvenlik başlıkları geldi.
  - `openssl s_client`: TLS 1.3. Zincir CA ile doğrulandı (`Verify return code: 0`). SAN'da localhost, makine adı, `.local`, loopback ve yerel IPv4 adresleri var; geçerlilik 800 gün.
  - Edge'de kurulum, giriş, enhanced navigation, açılır menü, kullanıcı ve davet sayfaları, 2FA (QR) gezildi: **CSP ihlali veya konsol hatası yok**.
- **Kullanıcı testi bekliyor (Phase 5 kabul kriteri 9):** Yerel ağdaki bir telefondan, kök sertifika eklendikten sonra uyarısız HTTPS bağlantısı.
  - Üretim derlemesi gerekir, ya da Development'ta `ListenOnLocalNetwork=true`.
  - İlk çalıştırmada güvenlik duvarı izni istenir.
  - Adımlar: `Installation.md`.
- Yeni testler (+21):
  - `CertificateTests` (5).
  - `SecurityHeadersTests` (14 olgu).
  - Dinleme adresi testi güncellendi.
  - İlerleme çubuğu testleri sınıf tabanlı hale getirildi (+1 olgu).
  - Anonim rota listesine `/certificate` eklendi.
- Test sonucu: 737 test; 736 başarılı, 1 atlandı; 0 uyarı. 2 ardışık tam çalıştırma yeşil.

## Phase 5 kabul kriterleri (Roadmap.md)

| # | Kriter | Sonuç | Kanıt |
|---|---|---|---|
| 1 | Kullanıcı yokken her istek `/setup`'a; `/setup` başka makineden açılmaz; kurulumdan sonra kapanır | ✔ | `SetupTests` (yönlendirme, uzak makine reddi, kurulum sonrası 404), `SetupServiceTests` |
| 2 | Authenticator anahtarı şifreli, kurtarma kodları hash'li (S7) | ✔ | `IdentityStoreTests.Authenticator_key_is_encrypted_at_rest`, `Recovery_codes_are_hashed_and_single_use`, `TwoFactorAccountsTests` |
| 3 | Google ve Microsoft Authenticator ile gerçek cihazda QR kurulumu ve giriş | ☐ **Kullanıcı testi** | Akış otomatik testte (`TwoFactorTests`, RFC 6238 TOTP) ve Edge'de script'te hesaplanan kodla doğrulandı. Gerçek telefonla deneme bekleniyor |
| 4 | Uç taraması: erişimsiz kullanıcı ve yaş sınırlı Child'da bütün uçlar 403/404 (S1, S2) | ✔ | `AccessControlTests` (anonim rota listesi, oturumsuz ret, kimlikli rotalarda erişimsiz kullanıcı ve Child), `UserManagementTests` (yönetim rotası) |
| 5 | FamilyAdmin yetki tablosunun her satırı için test | ◐ | Kullanıcı oluşturma ve davet, parola ve 2FA sıfırlama, kütüphane erişimi, ebeveyn kontrolü satırları: `UserManagementPolicyTests`, `UserManagementTests`, `InvitationTests`, `TwoFactorTests`. **Sunucu ayarları (Phase 10), metadata ve kapak düzenleme (Phase 6), izleme geçmişi ve transcoding (Phase 7) satırları o özelliklerle birlikte test edilecek** |
| 6 | 5 hatalı denemede kilit, hız sınırı 429, 2FA hatalı kod sayacı (S6) | ✔ | `AuthenticationTests` (kilit, 429), `TwoFactorTests.Wrong_codes_count_towards_lockout…`, `InvitationTests` (kayıt formu 429) |
| 7 | Tek oturum sonlandırılınca o cihaz en geç 60 sn içinde çıkar | ✔ | `SessionTests`, `SessionServiceTests` |
| 8 | `reset-admin`: geçici parola, 2FA sıfırlama, oturumları kapatma, denetim; yetkisiz çıkış kodu 2 | ✔ | `AdminRecoveryCommandTests` |
| 9 | Yerel ağdaki telefondan uyarısız HTTPS; özel ağ dışı IP'ler 403 | ◐ | 403: `LocalNetworkOnlyMiddlewareTests`. HTTPS: TLS 1.3 ve zincir doğrulaması `openssl` ile, sertifika `CertificateTests`. **Telefondan bağlantı kullanıcı testi bekliyor** (`Installation.md`) |
| 10 | `X-MM-Request` başlığı olmayan durum değiştiren API çağrıları 403 (S10) | ✔ | `ProgressApiTests`, `SecurityHeadersTests.Every_state_changing_api_requires_the_client_header` |

**Phase 5 durumu:** Otomatik olarak doğrulanabilen bütün kriterler karşılandı.
- Açık kalanlar:
  - Kriter 3 ve 9'un telefonla yapılacak kullanıcı testleri.
  - Kriter 5'in sonraki fazlara bağlı satırları.
- Phase 4'ten açık kalanlar: 375 px mobil görünüm ve Lighthouse.

---

## Phase 6 iş birimleri

**Karar (2026-11-30, kullanıcı):** Sıra 6.2 → 6.1 → 6.3 → 6.4 → 6.5 → 6.6 → 6.7/6.8 (önce saf ayrıştırıcılar, sonra kaynaklar ve tarayıcı).

| İB | İçerik | Durum |
|---|---|---|
| 6.2 | Dosya adı ayrıştırıcıları (film sürüm/parça, dizi/sezon/bölüm, ekstralar, altyazı, yerel görsel ve NFO adları), ≥200 örnekli test seti | ✔ (184332e) |
| 6.1 | Medya kaynakları, `SourceHealthMonitor`, çevrimdışı rozeti, yeniden bağlanınca artımlı tarama; kütüphane adını düzenleme, klasör çıkarma, kütüphane silme | ✔ (e2e81ee) |
| 6.3a | Tarayıcı çekirdeği: diff, parmak izi ile taşınma, Missing, sürüm/parça, ekstralar, eşleşmemiş içerik, harici altyazılar, ScanIssue | ✔ (af8668f) |
| 6.3b | `FolderWatcher`, zamanlanmış tarama, 30 günlük Missing temizliği, tarama sorunları arayüzü | ✔ (cb4478d) |
| 6.4a | Dizi, sezon, bölüm modeli; TV Shows taraması; dizi sayfası (sezon seçici), bölüm sayfası; ebeveyn kontrolü dizi üzerinden | ✔ (fdef51b) |
| 6.4b | "Sıradaki bölüm" (dizi sayfası ve ana sayfa şeridi), Devam Et etiketleri, dizinin izlenme durumu, TV için son eklenenler | ✔ (2addfa7) |
| 6.5a | Metadata modeli (tür, etiket, kişi, koleksiyon, dil/ülke, kilitler), NFO okuyucu, gömülü etiketler, öncelikli birleştirme, gösterim | ✔ (53dbe22) |
| 6.5b | Elle düzenleme ve alan kilitleri, toplu düzenleme | ✔ (1659ae1) |
| 6.5c | Kişi ve koleksiyon sayfaları, tür/etiket filtresi | ✔ (c2abf3d) |
| 6.6a | Görsel kaynak önceliği (yerel, gömülü, kare), HDR tone mapping, dizi/sezon kapakları, değişiklik tespiti | ✔ (eafe80f) |
| 6.6b | Elle kare seçimi, görsel yükleme, otomatiğe dönüş (kişi fotoğrafları kullanıcı kararıyla ertelendi) | ✔ (b5399cd) |
| 6.7 | Eşleşmemiş içerik sayfası; içerik derecelendirmesi düzenleme | ✔ (c95f8c2) |
| 6.8 | `Media-Naming.md` (tarayıcı bölümü), `Media-Processing.md`, hedef ölçek seed aracı | ✔ (724f799) |
| 6.9 | Kütüphane sayfası sayfalama (60 öğe), MediaFile (MediaItemId, State) indeksi — ölçek ölçümünden doğdu (kullanıcı onayı) | ✔ (a6186d2) |

### İB 6.2 notları

- `Application/Scanning/Naming`:
  - `MediaPathParser`: giriş noktası. Video yolu + kütüphane türü → Movie, Episode, Video, Extra, Unmatched veya Ignored.
  - `MovieNameParser`: sürüm (` - 4K`, `[Director's Cut]`) ve parça (`cd1`, `part2`). Parça yalnızca yıldan sonra aranır.
  - `EpisodeNameParser`: `S01E02`, çok bölümlü, `1x02`, sözcüklerle (Season/Sezon/Staffel …), sezon klasöründe `E02`/`Bölüm 2`/`2. Bölüm`, yayın tarihi, mutlak numara. Sezon klasörleri ve özel bölümler (sezon 0) de tanınır.
  - `ExtraNames`: ekstra klasörleri ve ekleri → `ExtraType` (Domain'e eklendi; değerler Database-Design ile aynı).
  - `SubtitleNameParser`, `LanguageCodes`, `LocalFileNames` (yerel görsel ve NFO adları), `NameText` (ortak temizleme, yıl, sürüm etiketleri).
- **Varsayım (veri biçimini etkiler):** Harici altyazı dilleri **ISO 639-2/B** olarak saklanır (`tur`, `ger`, `fre`). Bu, FFmpeg/Matroska'nın gömülü akışlarda bildirdiği biçimdir. `Media-Naming.md`'ye işlendi.
- Tarayıcı bağlantısı (kısmi, bilinçli):
  - `LibraryScanner` artık `MediaPathParser` kullanıyor. Örnek dosyalar ve NAS/Windows sistem klasörleri taranmıyor.
  - Ekstralar artık filmin ikinci kopyası olarak eklenmiyor. Ait oldukları filme bağlanmaları İB 6.3'te.
  - `..` içeren güvensiz yollar domain doğrulamasına kadar gidiyor ve atlananlara sayılıyor.
- **Henüz üretim kodunda kullanılmayanlar:**
  - `SubtitleNameParser` ve bölüm sonucu: İB 6.3, harici altyazı ve TV taraması.
  - `LocalFileNames`: İB 6.5 NFO ve İB 6.6 yerel görsel.
  - Hepsi testli; ilgili İB'lerde bağlanacak.
- **Bulunan ve düzeltilen hatalar:**
  - `season-all-poster.jpg` gibi adlar var olmayan bir videoya bağlanıyordu. Videoya özel görsel artık yalnızca klasörde o adda video varsa sayılıyor.
  - "Gizli klasör" kuralı `..` yollarını sessizce yutuyordu. Bu yollar artık domain doğrulamasına gidip tarama sorunu olarak raporlanıyor.
- Doküman: yeni `docs/Media-Naming.md` (P0 §6). Tarayıcı davranışı İB 6.3/6.8'de eklenecek.
- Yeni testler (+318):
  - `NamingCasesTests`: `naming-cases.txt`, 267 olgu (≥200 kuralı ayrıca test ediliyor; Phase 6 kabul kriteri 2'nin ilk yarısı). Her satır ayrı test.
  - `LocalFileNamesTests`, `LanguageCodesTests`.
  - `LibraryScannerTests` (+1).
- Test sonucu: 1055 test; 1054 başarılı, 1 atlandı; 0 uyarı. 2 ardışık tam çalıştırma yeşil.

---

### İB 6.1 notları

- **Kararlar (2026-11-30, kullanıcı):**
  - P0'daki kütüphane düzenleme, kütüphane silme ve klasör çıkarma 6.1'e eklendi (Roadmap güncellendi). İkisi de onay kutusu ve yeniden kimlik doğrulama ister; diskteki dosyalara dokunulmaz.
  - Kaynak durum geçişlerinde yöneticilere bildirim kaydı yazılır; zil İB 9.3'te.
- Application:
  - `SourceHealthService`: yoklama, geçiş, bildirim, yeniden bağlanınca tarama.
  - `SourceProbe`: 5 sn zaman aşımı.
  - `LibraryService`: `RenameAsync`, `RemoveFolderAsync`, `DeleteAsync`; eşlenmiş sürücü reddi (`LibraryError.MappedNetworkDrive`); klasör durumu artık AccessDenied'ı da tanıyor. Koda gömülü Türkçe durum mesajı kaldırıldı.
  - `NotificationType.SourceStatusChanged`.
- Infrastructure:
  - `LocalMediaFileSystem.ProbeFolder` ve `IsMappedNetworkDrive`.
  - `SourceHealthMonitor` (60 sn); `MediaManager:Sources:MonitorEnabled`.
- Web:
  - Kütüphane sayfasında klasörlerin son denetim zamanı.
  - "Kütüphane ayarları": ad, klasör çıkarma, kütüphane silme; yalnızca yöneticilere.
  - Silme sonrası bilgi mesajı; yeni metinler (tr/en/de).
- **Gerçek çalıştırma (Phase 6 kabul kriteri 1, Edge + gerçek dosya sistemi):**
  - Klasör (USB yerine) yeniden adlandırılarak çıkarıldı. 60 sn içinde "Çevrimdışı" göründü; film listede kaldı (çevrimdışı rozetiyle).
  - Geri alındı. 60 sn içinde "Çevrimiçi" oldu ve otomatik tarama, analiz ve kapak işleri çalıştı.
- Testler:
  - `SourceHealthServiceTests` (6): USB çıkar/tak, kayıtlar korunur, tarama kuyruğu, yalnızca etkin yöneticilere bildirim, erişim yok, ilk durum ve değişmeyen durum, takılan ağ yolu zaman aşımı.
  - `LibraryServiceTests` (+6): eşlenmiş sürücü, erişimsiz klasör, ad değiştirme, klasör çıkarma, silme, yetkisiz kullanıcı.
  - `LocalMediaFileSystemTests` (+4): gerçek ACL ile AccessDenied.
  - `LibrarySettingsTests` (3): görünürlük, akış, yeniden kimlik doğrulama.
  - Test yardımcıları: `FakeMediaFileSystem` (Detach/Attach/Deny/Hang/MapNetworkDrive), `FixedUserAccounts`.
- Test sonucu: 1074 test; 1073 başarılı, 1 atlandı; 0 uyarı. 2 ardışık tam çalıştırma yeşil.
- Not: İlk çalıştırmada bir test sıralama hatası yüzünden aralıklı başarısız oldu (aynı milisaniyede üretilen iki kimliğin sırası). Test düzeltildi; 5 ardışık çalıştırma yeşil.

---

### İB 6.3a notları

- **Kararlar (2026-11-30, kullanıcı):**
  - 6.3 ikiye bölündü. **6.3a:** tarayıcı çekirdeği ve veri modeli. **6.3b:** `FolderWatcher`, zamanlanmış tarama, 30 günlük Missing temizliği, tarama sorunları arayüzü.
  - Aynı film için **tek öğe, çok dosya**: aynı ad ve yıldaki dosyalar tek `Movie` altında toplanır; `VersionLabel`/`PartNumber` dosyada tutulur. Sürüm etiketi ve parça numarası aynı olan ikinci dosya yine eklenir, ama `Duplicate` (Info) tarama sorunu olarak raporlanır.
- **Veri modeli (migration `P6_3_Scanner`, Database-Design güncellendi):**
  - `MediaItem`: `ParentId` (kendine FK, Cascade), `ExtraType`, `IsUnmatched`.
  - `MediaFile`: `Fingerprint` (≤32), `VersionLabel` (≤50), `PartNumber`; kısmi indeks `IX_MediaFile_Fingerprint_Missing` (`State = 2`).
  - Yeni tablolar:
    - `ExternalSubtitle`: UX (MediaFileId, RelativePath NOCASE).
    - `ScanIssue`: klasör ve iş silinince Cascade; IX (LibraryFolderId, CreatedAt).
- **Paket:** `System.IO.Hashing` 11.0.0 (MIT), parmak izi için (ADR-0018). Third-Party-Licenses'a işlendi.
- **`LibraryScanner` yeniden yazıldı (Architecture §6.3):**
  - Kütüphane genelinde çalışır.
  - Klasör yoklaması: çevrimdışı ise dokunulmaz; erişim yoksa `AccessDenied` sorunu yazılır.
  - Fark: yeni, değişmiş, geri gelen (`Restored`) ve kaybolan dosyalar. Kaybolan dosya silinmez; `Missing` olur ve ilk kaybolma zamanı korunur.
  - Taşınma: yeni dosyanın parmak izi kayıp bir dosyanınkiyle aynıysa kayıt yeni konuma bağlanır. Aynı taramada kaybolanlar ve önceki taramalardan beri kayıp olanlar aday olur; başka bir klasöre taşınma da dahil (kütüphane içinde). Öğe kimliği ve kullanıcı verisi korunur.
  - Ekstralar filmlerden sonra işlenir. Sahip, ekstranın ait olduğu klasörde dosyası olan filmdir. Klasörde birden çok film varsa ekstra dosyasının adı hangi filmin adıyla başlıyorsa o seçilir (en uzun eşleşme). Sahip bulunamazsa ekstra eşleşmemiş içerik olarak eklenir ve `ExtraWithoutOwner` sorunu yazılır.
  - Movies kütüphanesinde tanınmayan dosyalar `Video` + `IsUnmatched` olarak eklenir. Eşleşmemiş içerik sayfası İB 6.7'de.
  - Harici altyazılar: videonun klasöründe veya `Subs`/`Subtitles`/`Altyazı`/`Altyazılar` alt klasöründe aranır. Eşleştirme sırası:
    1. Tam ad (`This.Is.srt` → `This.Is.mkv`; bu durumda addaki dil ve bayraklar yok sayılır). Media-Naming.md'deki "dil sanılan sözcük" kuralı gereği.
    2. Dil ve bayraklar çıkarılmış ad.
    3. Klasördeki tek video.

    Sahipsiz altyazı için `OrphanSubtitle` (Info) yazılır. Silinen altyazının kaydı kaldırılır; çevrimdışı klasörlerinkine dokunulmaz.
  - Tarama sorunları: taranan (veya okunamayan) klasörlerin önceki sorunları silinir, bu taramanınkiler yazılır. Çevrimdışı klasörün sorunları korunur. Sorunlar tarama işine bağlanır.
  - Kodlar: AccessDenied, InvalidPath, Duplicate, ExtraWithoutOwner, OrphanSubtitle, Unreadable.
  - Parmak izi yeni ve değişen dosyalar için hesaplanır. 6.3 öncesinden kalan, parmak izi olmayan dosyalar için bir kez hesaplanır (ADR-0018'e not eklendi). Değişmeyen dosya yeniden okunmaz.
  - Mevcut dosyaların sürüm/parça bilgisi dosya adına göre güncellenir.
  - Özet: `Missing`, `Restored`, `Moved`, `Issues` alanları eklendi.
- **Erişim (ADR-0015):** Ebeveyn kontrolünde öğenin yaş sınırı yoksa önce sahibinin (ekstralar için film), o da yoksa kütüphanenin varsayılanı geçerlidir. Böylece 18+ bir filmin fragmanı çocuk profiline açılmaz. Filtre tek bir COALESCE ifadesine sadeleşti.
- **Diğer:**
  - FFprobe yalnızca `Present` dosyaları analiz eder.
  - Ekstralar kütüphane listesinde, "son eklenenler" şeridinde ve kütüphane öğe sayısında görünmez.
  - `IMediaFileSystem.ComputeFingerprint`: baş ve son 1 MB + boyut, XxHash64. Dosya yalnızca okunur (`FileShare.ReadWrite|Delete`). Gizli, sistem veya reparse point ise ya da okunamıyorsa `null`.
- **Web (içerik sayfası):**
  - Sürüm/parça seçimi (`?file=`, sunucu tarafı bağlantı).
  - Dosya kartlarında sürüm başlığı ve "Erişilemiyor" rozeti.
  - Harici altyazı listesi.
  - "Ekstralar" şeridi.
  - Ekstra sayfasında sahibine dönüş bağlantısı ve ekstra türü.
  - Yeni metinler (tr/en/de); `ExtraType` görünen adları.
- **Gerçek çalıştırma (Edge, FFmpeg ile üretilen sentetik dosyalar, gerçek dosya sistemi):**
  - Film + 4K sürümü tek öğe oldu. Sürüm seçimi doğru akışı oynattı.
  - İki harici altyazı bağlandı (`Subs` klasöründeki dahil).
  - Fragman filmin altında listelendi ve kütüphane listesinde görünmedi. Sahipsiz fragman ve tanınmayan dosya eşleşmemiş içerik oldu (2 sorun kaydı).
  - Bir dosya başka klasöre taşınıp yeniden adlandırıldı ve "Tara" denildi: `Moved: 1`, `Added: 0`. Aynı öğe sayfası yeni yoldan oynatılabiliyor.
  - Konsol ve CSP hatası yok.
- **Bilinen konu (önceden vardı):** İçerik sayfası sorgusu (`Files` → `Streams` Include) EF Core'un "birden çok koleksiyon" uyarısını logluyor. `AsSplitQuery` Application katmanından çağrılamıyor (Relational paketi). Ele alınması önerilir: Infrastructure'da varsayılan sorgu bölme davranışı veya akışların ayrı yüklenmesi.
- **Sınırlar:**
  - 6.3 öncesinde aynı filmin sürümleri için ayrı ayrı oluşmuş öğeler birleştirilmez (kullanıcı verisi kararı gerektirir).
  - TV Shows kütüphanesi taraması İB 6.4'te.
- **Testler:**
  - `LibraryScannerTests` (23):
    - Sürüm/parça birleştirme, kopya sorunu.
    - Ekstra sahibi (aynı klasörde çok film dahil), sahipsiz ekstra, eşleşmemiş içerik.
    - Kaybolma/geri gelme, yeniden adlandırma ve klasörler arası taşınma, önceki taramadan beri kayıp dosyanın bulunması.
    - Okunamayan dosya, harici altyazı eşleştirme/silme, erişimsiz klasör, sorunların değiştirilmesi, parmak izinin yeniden hesaplanmaması.
  - `MediaAccessTests` (+2): ekstranın derecesinin sahibinden gelmesi, ekstraların listelerden gizlenmesi ve içerik sayfasında listelenmesi.
  - `MediaProbeServiceTests` (+1): kayıp dosyalar analiz edilmez.
  - `LocalMediaFileSystemTests` (+3): gerçek dosyalarla parmak izi (yalnızca baş ve son, boyut, gizli dosya, yazmak için açık dosya).
  - `MediaPagesTests` (+1): sürüm seçimi, altyazılar, ekstralar.
- Test sonucu: 1095 test; 1094 başarılı, 1 atlandı; 0 uyarı. 2 ardışık tam çalıştırma yeşil.

---

### İB 6.3b notları

- **Kararlar (2026-11-30, kullanıcı):**
  - Klasör izleyicisi bir değişiklik görünce **kütüphanenin tamamının** taramasını kuyruğa alır; alt klasör taraması yapılmaz. Nedeni: taşınma ve kayıp tespiti kütüphane genelinde çalışıyor. Architecture §6.2 güncellendi.
  - Kayıp dosya saklama süresi yapılandırmada: `MediaManager:Scanning:MissingRetentionDays` (30). Yönetim ekranına taşınması Phase 10'da.
- **Teknik karar (gerekçeli):** İzleyici yalnızca **sabit disklerde** çalışır. Çıkarılabilir diskte açık `FileSystemWatcher` tanıtıcısı "güvenli kaldır"ı engeller. USB disk ve ağ klasörleri zamanlanmış tarama ve yeniden bağlanma taramasıyla güncellenir. Kütüphane ayarlarındaki yardım metni bunu söylüyor.
- **İş kuyruğu davranışı değişti (Architecture §6.1):** Yeni istek yalnızca **kuyrukta bekleyen** işle birleşir. Çalışan işe katılmaz: tarama sürerken gelen değişiklik bir sonraki taramayı kuyruğa alır. İşçi tek olduğu için aynı kütüphanenin iki taraması aynı anda çalışmaz.
- **Domain:**
  - `MediaLibrary.ConfigureScanning`: aralık 0 (kapalı) veya 15 dk–1 hafta, izleme açık/kapalı.
  - `DomainErrorCode.ScanIntervalInvalid`.
- **Application:**
  - `ScanningOptions`: `MissingRetentionDays`, `WatcherDebounceSeconds`, `BackgroundEnabled`. Başlangıçta doğrulanır; test sunucusu kapatır.
  - `ScanScheduler`: aralığı dolan kütüphaneleri dakikada bir kuyruğa alır. Ölçüt son tarama veya son tarama işidir; başarısız iş de sayılır, böylece başarısız tarama her dakika yeniden denenmez. Çevrimdışı, kapalı ve taranamayan türler atlanır. Bakım işi günde bir kez kuyruğa alınır.
  - `MissingFileCleanup` + `MaintenanceJobHandler`: süresi dolan kayıp dosyalar silinir. Dosyası kalmayan öğe izleme verisi ve ekstralarıyla gider. İş mesajı: `MissingFilesRemoved`.
  - `LibraryService`:
    - `ConfigureScanningAsync`.
    - Ayrıntıda tarama sorunları: yöneticilere; önem sırasıyla, en fazla 200, toplam sayı ayrıca.
    - `LibraryError.ScanIntervalInvalid`.
- **Infrastructure:**
  - `FolderWatcher` (`BackgroundService`): 60 sn'de bir veritabanıyla eşitlenir. Son olaydan sonra sessiz süre bekler. Tampon taşarsa kütüphane taranır ve izleyici yeniden kurulur.
  - `ScanSchedulerService` (dakikada bir).
  - `JobQueue` birleştirme kuralı (yukarıda).
- **Web:**
  - Kütüphane ayarlarında "Tarama" kartı: aralık seçimi (kapalı, 1/3/6/12 saat, günde bir, haftada bir) ve izleme kutusu.
  - "Tarama sorunları" bölümü: önem rozeti, sorun metni, klasör, dosya, ayrıntı; yalnızca yöneticilere.
  - Metinler (tr/en/de), `ScanIssueCode`/`ScanIssueSeverity` görünen adları.
  - `appsettings.json`'a `Scanning` bölümü.
- **Gerçek çalıştırma (Edge, gerçek dosya sistemi, bekleme süresi 3 sn):**
  - İzleyici klasörü izlemeye başladı. Bir video kopyalandı; 5 sn sonra tarama kendiliğinden kuyruğa alındı ve "Added: 1" oldu. Ardından analiz ve kapak çalıştı, öğe listede göründü.
  - Tarama sorunları listesi (sahipsiz ekstra) ve tarama ayarlarının kaydedilmesi çalıştı.
  - Not: yeni eklenen kütüphanenin klasörü en geç 60 sn içinde izlemeye alınır.
- **Phase 6 kabul kriterleri:**
  - Kriter 3 (yeniden adlandırma ve taşınmada izleme geçmişi korunur) karşılanıyor: `LibraryScannerTests` taşınma testleri. Kayıt ve öğe kimliği korunduğu için izleme verisi de korunur.
  - Kriter 4 (silinen dosya 30 gün Missing kalır, sonra temizlenir; zaman taklitli test) karşılanıyor: `MissingFileCleanupTests`.
- **Testler:**
  - `ScanSchedulerTests` (4), `MissingFileCleanupTests` (2).
  - `FolderWatcherTests` (5, gerçek `FileSystemWatcher`).
  - `JobWorkerTests` (+1): çalışan işe katılmama.
  - `MediaLibraryTests` (+6), `LibraryServiceTests` (+2), `LibrarySettingsTests` (+1).
- Test sonucu: 1116 test; 1115 başarılı, 1 atlandı; 0 uyarı. 2 ardışık tam çalıştırma yeşil.

### İB 6.4 kararları (2026-11-30, kullanıcı)

- 6.4 ikiye bölündü. **6.4a:** model, TV Shows taraması, sayfalar, ebeveyn kontrolü. **6.4b:** "Sıradaki bölüm", Devam Et etiketleri, dizinin izlenme durumu, TV için son eklenenler.
- Dizi sayfası tek sayfa: sezon seçici (`?season=N`, sunucu tarafı bağlantı) ve seçilen sezonun bölüm listesi. P0'daki "Seasons" sayfası, sezonu seçilmiş dizi sayfasıdır. Bölüm sayfası içerik sayfasını "Dizi › Sezon" yoluyla kullanır.
- Yayın tarihli bölümler (`Dizi 2024-01-15`) yayın yılı numaralı sezona gider (sezon 2024) ve yayın tarihine göre sıralanır (`PremiereDate`).

### İB 6.4a notları

- **Domain:**
  - `Series`, `Season`, `Episode` (TPH).
  - `MediaItem`: `SeriesId`, `IndexNumber`, `IndexNumberEnd`, `PremiereDate` (`DateOnly`: takvim tarihi, saat dilimi kayması olmaz; Database-Design güncellendi).
  - Dizi ve sezona dosya eklenemez.
  - Sezon ve bölümün adı boş olabilir. Arayüz "1. Sezon", "Özel bölümler", "2. Bölüm", "3–4. Bölüm" veya yayın tarihini kullanıcının dilinde gösterir (metin koda gömülmez).
- **Veri:** Migration `P6_4_Series`: yeni sütunlar, IX (ParentId, IndexNumber), IX (SeriesId), SeriesId FK (NoAction; silme ParentId zinciriyle yürür).
- **Tarayıcı:**
  - TV Shows kütüphaneleri artık taranır (`LibraryService.SupportedKinds`).
  - Bölümler dizi (ad + yıl; klasörler ve diskler arası) → sezon → bölüm (numara, yoksa yayın tarihi) olarak bağlanır. Yayın tarihli bölümler yayın yılı sezonuna gider.
  - Aynı bölümün ikinci dosyası kopya sorunu olarak raporlanır.
  - Dizi ekstraları diziye bağlanır: sahip, bölüm dosyaları ekstranın klasöründe veya altında olan tek dizidir.
  - Kayıp/taşınma kuralları filmlerle aynıdır.
- **Boş kalan sezon ve diziler:** `MediaHierarchy.RemoveEmptyContainersAsync`, kayıp dosya temizliğinden ve klasör çıkarmadan sonra boş kalan sezonları ve bölümü kalmayan dizileri siler (ekstraları ve izleme verisiyle).
- **Erişim:** Yaş sınırı sırası: öğe → üst öğe → dizi → kütüphane varsayılanı. 18+ dizinin bölümü, akışı ve sayfası çocuk profiline 404 döner (`AccessControlTests`). Yeni rota `/series/{id}` erişim rota listesine eklendi.
- **Sorgular:**
  - Kütüphane listesinde yalnızca diziler görünür; sezon ve bölümler görünmez.
  - Dizi kartı: kendi posteri yoksa ilk bölümün görselleri (`MediaCard.ImageItemId`). Gerçek dizi kapakları İB 6.6'da.
  - Dizi kartının çevrimdışı durumu bölümlerinin dosyalarından türetilir.
  - `GetSeriesAsync`: sezonlar (özel bölümler en sonda), seçilen sezonun bölümleri (kullanıcının izlendi/yarım durumu), ekstralar.
- **Web:**
  - `/series/{id}?season=N`: dizi sayfası (koyu başlık, sezon seçici, bölüm listesi, ekstralar).
  - Bölüm sayfası "Dizi › Sezon" yolunu gösterir. `/items/{diziId}` ve `/items/{sezonId}` dizi sayfasına yönlenir.
  - Kart bağlantıları türe göre (`MediaImages.Link`).
  - Yeni metinler (tr/en/de).
- **Gerçek çalıştırma (Edge, FFmpeg ile üretilen 4 bölüm + fragman):**
  - Kütüphanede tek dizi kartı (ilk bölümün görseliyle).
  - Dizi sayfasında "2015 · Dizi · 3 sezon · 4 bölüm", sezon seçici (özel bölümler en sonda), bölüm listesi, fragman ekstralarda.
  - Özel bölümler seçilebildi. Bölüm sayfasında "Dizi › 1. Sezon" yolu ve oynatıcı var.
  - Bulunan küçük tekrar (adsız bölümde etiketin iki kez görünmesi) düzeltildi.
- **Bilinen aralıklı test:** `FfmpegFrameSourceTests.Temporary_frame_file_is_removed_on_dispose` bir çalıştırmada başarısız oldu, sonraki iki tam çalıştırmada geçti. Bu İB'nin değiştirmediği bir alan; izleniyor.
- **Testler:**
  - `TvScannerTests` (5), `SeriesQueriesTests` (2), `SeriesTests` (4, Domain), `SeriesPagesTests` (2).
  - `AccessControlTests` (+2), `MissingFileCleanupTests` (+1), `LibraryServiceTests` (+1).
  - Desteklenmeyen tür testleri artık Photos'u kullanıyor.
- Test sonucu: 1132 test; 1131 başarılı, 1 atlandı; 0 uyarı. 2 ardışık tam çalıştırma yeşil.

### İB 6.4b notları

- **Varsayılanlar (Database-Design §5'e uygun; veri modeli ve güvenliği etkilemez, açıkça listelendi):**
  - "Sıradaki": izlemeye başlanan dizide izlenmemiş ilk bölüm (sezon/bölüm sırası). Özel bölümler hariç.
  - Yarıda kalan bölüm yalnızca "Devam Et"te görünür (tekrar yok).
  - Şerit en son etkinliğe göre sıralanır, en fazla 20 dizi.
- **Application (`PlaybackProgressService`):**
  - `GetNextUpAsync` (ana sayfa şeridi).
  - `GetNextEpisodeAsync` (dizi sayfası düğmesi: Start/Resume/Next).
  - `ContinueWatchingItem.Episode` (dizi adı, sezon/bölüm).
- **Application (`MediaQueries`):**
  - `SeriesDetails.PlayedEpisodeCount`.
  - TV için "son eklenenler" diziyi en son eklenen bölümüne göre sıralar.
- **Web:**
  - Ana sayfada "Sıradaki" şeridi.
  - "Devam Et" kartı ve hero'da bölümler için dizi adı ve `S01 · B02` kodu (tr B, en E, de F).
  - Dizi sayfasında oynatma düğmesi ("İzlemeye başla" / "Devam et" / "Sıradaki bölüm" + kod) ve "1/4 bölüm izlendi".
- **Kapsam dışı:** Elle "izlendi/izlenmedi" işaretleme (P0 §7) henüz yok. Oynatıcı ve izleme geçmişiyle birlikte Phase 7'de ele alınacak.
- **Gerçek çalıştırma (Edge, sentetik bölümler, ilerleme `/api/progress` ile bildirildi):**
  - Başlangıçta düğme "İzlemeye başla · S01 · B01".
  - Pilot izlenince ana sayfada "Sıradaki" şeridinde "Dizi · S01 · B02" çıktı. Dizi sayfasında "Sıradaki bölüm · S01 · B02" ve "1/4 bölüm izlendi" göründü.
  - 2. bölüm yarıda bırakılınca hero "Dizi · S01 · B02" oldu, "Sıradaki" şeridi kayboldu ve düğme "Devam et" oldu.
- **Testler:**
  - `NextUpTests` (5): başlangıç, sıradaki, devam, sezon geçişi ve özel bölümler, sıralama ve ebeveyn kontrolü.
  - `SeriesQueriesTests` (+1): son eklenen sırası.
  - `SeriesPagesTests` (+1).
- Test sonucu: 1139 test; 1138 başarılı, 1 atlandı; 0 uyarı. 2 ardışık tam çalıştırma yeşil.

### İB 6.5 kararları (2026-12-01, kullanıcı)

- 6.5 üçe bölündü:
  - **6.5a:** metadata veri modeli (açıklama, orijinal başlık, tür, etiket, kişi, koleksiyon, dil/ülke, alan kilitleri); NFO okuyucu; gömülü etiketler; tarayıcıda öncelikli birleştirme; içerik ve dizi sayfasında gösterim.
  - **6.5b:** elle düzenleme formu ve alan kilitleri; kütüphane sayfasından toplu düzenleme.
  - **6.5c:** gezinme: kişi sayfası, koleksiyon sayfası, kütüphane sayfasında tür/etiket filtresi.
- **Gömülü başlık (P0 §6 istisnası, ADR-0033):** Yalnızca "temiz" görünüyorsa dosya adı başlığının önüne geçer. Diğer gömülü alanlar P0 sırasına uyar. CLAUDE.md onaylı istisnalar listesine ve P0'a işlendi.
- **Dil ve ülke (ADR-0033):**
  - Dil `OriginalLanguage` alanında ISO 639-2/B kodu.
  - Ülkeler `MediaItemCountry` tablosunda ISO 3166-1 kodları.
  - NFO ülke adları `RegionInfo` ile çevrimdışı koda çevrilir.

### İB 6.5a notları

- **ADR-0033:** yerel metadata birleştirme, gömülü başlık istisnası, dil/ülke kodları. CLAUDE.md onaylı istisnalarına ve P0'a işlendi.
- **Domain (`Domain/Metadata`):**
  - `Genre`, `Tag`, `Person`, `Collection` (`NamedEntity`: kırpılmış ad + `TextFolding` anahtarı), `CollectionItem`, `MediaPerson` (`PersonRole`), `ItemCountry`.
  - `MetadataField` bayrakları (kilitler).
  - `MediaItem`: `OriginalTitle`, `Overview`, `PersonalRating`, `OriginalLanguage`, `LockedFields`, `NfoModifiedAt`, `MetadataRefreshedAt`; türler, etiketler, kişiler, ülkeler; doğrulamalı setter'lar.
  - `MediaFile`: gömülü başlık, yıl, tür, açıklama (`EmbeddedMetadata`).
- **Veri:** Migration `P6_5_Metadata` (8 yeni tablo, yeni sütunlar). Database-Design güncellendi.
- **Altyapı:**
  - FFprobe kapsayıcı etiketleri okunur (MKV büyük harf, MP4 küçük harf; yıl tarihten).
  - `IMediaFileSystem.ReadText`: salt okunur, boyut sınırlı, gizli/reparse point dosya okunmaz.
  - **Bölünmüş sorgular varsayılan** (`QuerySplittingBehavior.SplitQuery`). 6.3a'da not edilen EF "birden çok koleksiyon" uyarısı giderildi; gerçek çalıştırmada log uyarısız.
- **Application (`Application/Metadata`):**
  - `NfoParser` (XXE kapalı, 1 MB sınırı, adres-NFO yok sayılır), `NfoLocator`, `EmbeddedTitles.IsClean`, `CountryCodes` (`RegionInfo` ile çevrimdışı).
  - `MetadataFiles.Primary`.
  - `LocalMetadataService`: her seferinde bütün kaynakları yeniden okur; kilitli alanlar korunur; tür/etiket/kişi/koleksiyon ada göre paylaşılır; film koleksiyonu NFO `set` ile eşitlenir.
  - `OrphanMetadataCleanup`: günlük bakımda boşta kalan adlar silinir.
- **Tarayıcı:**
  - `.nfo` dosyaları listelenir.
  - Yeni, değişen ve taşınan öğeler, NFO'su eklenen, değişen veya silinen öğeler ve hiç birleştirilmemiş (6.5 öncesi) öğeler taramanın sonunda birleştirilir. Analiz servisi de analiz ettiği öğeleri birleştirir.
- **Bulunan ve düzeltilen hata (tasarımda):** NFO filmi veya diziyi yeniden adlandırınca sonraki taramada yeni sürüm/bölüm ayrı öğe olacaktı (gruplama anahtarı başlıktı). Gruplama artık öğenin dosyalarından ayrıştırılan anahtarı da kullanır (`New_version_joins_a_movie_renamed_by_its_nfo`, dizi testi).
- **Web:**
  - İçerik ve dizi sayfasında tür rozetleri ve açıklama.
  - "Bilgiler" bölümü: orijinal başlık (başlıktan farklıysa), yönetmen, senaryo, yapımcı, ülke ve dil adları kullanıcının dilinde, kişisel puan, etiketler, koleksiyon.
  - "Oyuncular" (karakterleriyle).
  - Metinler tr/en/de.
- **Gerçek çalıştırma (Edge; FFmpeg ile etiketli dosyalar ve elle yazılmış NFO):**
  - NFO'lu film: başlık, yıl 2005, türler, açıklama, yönetmen/senaryo, "Türkiye", 9/10, koleksiyon, oyuncular ve karakterleri.
  - Temiz gömülü başlıklı dosya: başlık, yıl 1999, tür ve açıklama gömülü etiketlerden geldi.
  - Sürüm adı gömülü başlıklı dosya: dosya adı başlığı "Kirli" korundu.
  - Log uyarısız.
- **Testler:**
  - `NfoParserTests` (37: NFO, XXE, temiz başlık, ülke kodları, NFO yerleri).
  - `LocalMetadataTests` (7: NFO, gömülü etiket, kilit, NFO değişimi/silinmesi, yeniden adlandırılan filme yeni sürüm, dizi/sezon/bölüm NFO, 6.5 öncesi öğe, boşta kalan ad temizliği).
  - `FfprobeOutputParserTests` (+4), `MetadataRulesTests` (3), `MetadataPagesTests` (1).
- Test sonucu: 1191 test; 1190 başarılı, 1 atlandı; 0 uyarı. 2 ardışık tam çalıştırma yeşil.

### İB 6.5b kararları (2026-12-01, kullanıcı)

- **Otomatik kilit:** Elle değiştirilen alan otomatik kilitlenir. Formda alan başına kilit gösterilir. Kilidi kaldırılıp kaydedilen alan hemen yerel kaynağına (NFO → gömülü → dosya adı) döner.
- **Toplu düzenleme:** tür ekle/çıkar, etiket ekle/çıkar, koleksiyona ekle/çıkar (kişisel puan yok). Toplu değişiklik de ilgili alanı kilitler.
- **Kişi düzenleyici:** sunucu tarafı metin alanları. Oyuncular satır başına `Ad | Karakter` (sıra = jenerik sırası); yönetmen, senaryo ve yapımcı virgülle ayrılır. JavaScript gerekmez.
- **Yetki (K2, Architecture §5.5):** SuperAdmin, Admin ve FamilyAdmin (erişebildiği kütüphanelerde).

### İB 6.5b notları

- Kararlar yukarıda. P0 §6'ya otomatik kilit ve toplu işlem kapsamı işlendi.
- **Erişim:** `UserAccessContext.CanEditMetadata` (Admin, SuperAdmin; FamilyAdmin erişebildiği kütüphanelerde, K2). Öğe her zaman erişim filtresinden geçer; erişilemeyen öğe 404.
- **Application (`MetadataEditService`):**
  - `GetAsync`, `SaveAsync(id, version, values)`, `BulkAsync`.
  - Değişen alanlar kilitlenir. Kilidi kaldırılan alanlar `LocalMetadataService` ile hemen yerel kaynağa döner.
  - Formda olmayan alanların kilitleri (koleksiyon, kapak, derecelendirme) korunur.
  - Sürüm farkında `Conflict` döner; form güncel değerlerle yeniden yüklenir.
  - Dil ve ülke ad veya kodla girilebilir (`Türkçe` → `tur`, `Türkiye` → `TR`).
  - Doğrulama alan adıyla döner; arayüz yerelleştirilmiş metin gösterir, istisna mesajı gösterilmez (ADR-0031).
  - Ortak ad önbelleği `MetadataNames` (birleştirme ve düzenleme aynı tür/etiket/kişi kaydını kullanır).
- **Bulunan ve düzeltilen hatalar (testlerle):**
  - Toplu düzenleme, öğede zaten olan türü (farklı yazımla) "değişti" sayıyordu.
  - Ülke karşılaştırması sıraya bağlıydı; veritabanı sırayı korumadığı için her kayıtta "değişti" görünebilirdi.
  - Form bağlamada işaretsiz kutularda sözlük `null` geliyordu (500).
- **Web:**
  - `/items/{id}/edit`: sunucu tarafı form; her alanın yanında kilit kutusu. Oyuncular satır başına `Ad | Karakter`; listeler virgülle.
  - İçerik ve dizi sayfasında "Düzenle" düğmesi (yalnızca yetkiliye) ve "kaydedildi" bildirimi.
  - Kütüphane sayfasında "Toplu düzenle" (`?bulk=true`): seçim listesi, "Tümünü seç" bağlantısı (`&all=true`, JavaScript yok), işlem ve ad.
  - Metinler tr/en/de. Erişim rota listesine `/items/{id}/edit` eklendi.
- **Gerçek çalıştırma (Edge):**
  - Form NFO değerleriyle doldu.
  - Başlık ve türler değiştirilip kaydedildi: sayfaya dönüldü, bildirim göründü, yalnızca Title ve Genres kilitlendi.
  - Toplu "Etiket ekle: Arşiv" 3 içeriğe uygulandı ve etiket içerik sayfasında göründü.
  - Log uyarısız.
- **Testler:**
  - `MetadataEditServiceTests` (9): otomatik kilit, tarama sonrası korunma ve kilidi kaldırınca kaynağa dönüş, çakışma/geçersiz değer/bilinmeyen kod, formda olmayan kilitler, rol ve kütüphane yetkisi, toplu işlemler.
  - `MetadataEditPagesTests` (4).
  - `AccessControlTests` rota listesi güncellendi.
- Test sonucu: 1204 test; 1203 başarılı, 1 atlandı; 0 uyarı. 2 ardışık tam çalıştırma yeşil.

### İB 6.5c notları

- **Varsayılanlar (P0 sayfa listesi; veri modeli ve güvenliği etkilemez):**
  - Kişi sayfası içerikleri göreve göre gruplar; bölümdeki görev dizi olarak gösterilir.
  - Koleksiyon listesi ve koleksiyon sayfası koleksiyon sırasıyla (yıl).
  - Tür ve etiket filtresi kütüphane sayfasında bağlantılarla çalışır.
  - Kullanıcının görebildiği hiçbir içeriği olmayan kişi veya koleksiyon "yok" sayılır (adı sızmaz).
- **Application (`MediaQueries`):** `GetLibraryItemsAsync(genre, tag)` (Türkçe büyük/küçük harften bağımsız), `GetLibraryFiltersAsync`, `GetPersonAsync`, `GetCollectionsAsync`, `GetCollectionAsync`. Hepsi erişim filtresinden geçer (ADR-0015).
- **Web:**
  - `/people/{id}` (görev rafları, oyuncuda karakter), `/collections`, `/collections/{id}`; kenar çubuğu ve mobil menüde "Koleksiyonlar".
  - Kütüphane sayfasında tür ve etiket filtre çubukları (`?genre=`, `?tag=`; seçili olan `aria-current`; sonuç yoksa mesaj).
  - Bilgi bölümünde kişi, etiket ve koleksiyon adları bağlantı oldu; tür rozetleri kütüphane filtresine gider.
  - Metinler tr/en/de.
  - Erişim rota listesine `/people/{id}` ve `/collections/{id}` eklendi.
- **Bulunan ve düzeltilen hata:** Koleksiyon listesi sorgusu EF tarafından çevrilemiyordu (projeksiyonda DbSet). Sorgu basit birleştirmeye çevrildi, gruplama bellekte yapılıyor.
- **Gerçek çalıştırma (Edge, NFO'lu test medyası):**
  - Tür filtresi: "Dram" seçiliyken yalnızca ilgili film listelendi.
  - Koleksiyonlar sayfası, koleksiyon sayfası ve içerikten kişi sayfası açıldı ("Oyuncu" rafı, karakter "Sadık").
  - Log uyarısız.
- **Testler:** `BrowseQueriesTests` (4: görev grupları, bölüm → dizi, erişim/ebeveyn kontrolü, koleksiyon sırası, Türkçe harf duyarsız filtre), `BrowsePagesTests` (2).
- Test sonucu: 1210 test; 1209 başarılı, 1 atlandı; 0 uyarı. 2 ardışık tam çalıştırma yeşil.

### İB 6.6 kararları (2026-12-01, kullanıcı)

- 6.6 ikiye bölündü:
  - **6.6a (otomatik):** kaynak önceliği (yerel görsel → gömülü kapak → video karesi), HDR tone mapping, gerçek dizi ve sezon kapakları (ilk bölüm geçici çözümü kalkar), yeniden taramada değişiklik tespiti.
  - **6.6b (kullanıcı):** elle kare seçimi, görsel yükleme (S12), otomatiğe dönüş, kişi fotoğrafları.
- **Kare seçici:** zaman kaydırıcısı ve canlı önizleme (sunucuda tek kare, önbelleğe alınmaz). Birkaç satır vanilla JS; JS olmadan da çalışır (zaman alanı + "Önizle").
- **Görsel türleri:**
  - Seçilen kare poster, backdrop ve thumb'ı yeniden üretir.
  - Yüklemede tür seçilir: poster yalnızca posteri, backdrop backdrop ve thumb'ı değiştirir.
- **Kişi fotoğrafları ertelendi** (kullanıcı onayı, hızlanma kararı): v1 sonrasına bırakıldı.

### Çalışma düzeni kararı (2026-12-01, kullanıcı)

"Hızlanalım; kullanımı pek etkilemeyen adımlar atlanabilir." Bundan sonra:
- İB başına tek tam test çalıştırması (iki yerine).
- Tarayıcı doğrulaması yalnızca kullanıcı arayüzü ağırlıklı İB'lerde.
- Kısa dokümantasyon.
- Kullanımı az etkileyen kapsam öğeleri atlanır ve atlananlar açıkça listelenir.

### İB 6.6a notları

- **Kaynak önceliği:** `ArtworkService.RefreshAsync`. Kullanıcı → yerel görsel → gömülü kapak (yalnızca poster) → video karesi.
  - Yerel görsel adları `LocalFileNames` ile tanınır. Videoya özel ad (`Film-poster.jpg`) genel addan (`poster.jpg`) önce gelir. Thumb yoksa backdrop görseli kullanılır.
  - Yerel dosya yolu ve değişiklik zamanı saklanır (migration `P6_6_Artwork`): dosya değişince yeniden üretilir, silinince kareye dönülür.
  - Okunamayan veya sınırları aşan (20 MB, 50 MP) yerel görselde de kareye dönülür.
- **Dizi ve sezon kapakları:** dizi klasöründen, `seasonNN-poster.jpg` dosyasından veya sezon klasöründen; yoksa ilk bölümün karesinden. 6.4a'daki ilk bölüm görseli geçici çözümü kaldırıldı.
- **HDR:** HDR10, Dolby Vision ve HLG karesi tone mapping ile alınır.
  - **Gerçek FFmpeg ile bulunan hata:** Architecture'daki ilk süzgeç zinciri "no path between colorspaces" veriyordu. Doğrusallaştırma ve birincil dönüşüm tek `zscale` adımına alındı; gerçek FFmpeg testiyle doğrulandı.
  - Süzgeç yoksa düz kare alınır.
- **Altyapı:** `IMediaFileSystem.ListFiles`, `IVideoFrameSource` (HDR biçimi, gömülü kapak), `IArtworkRenderer` (tür seçimi, yerel dosyadan üretim).
- **Testler:** `ArtworkServiceTests` (7: öncelik, değişiklik/silinme, okunamayan görsel, gömülü kapak + HDR, kullanıcı görseli, dizi/sezon), `FfmpegFrameSourceTests` (+2 gerçek FFmpeg: HDR10, gömülü kapak), `SkiaImagingTests` (+1).
- Test sonucu: 1215 test; 1214 başarılı, 1 atlandı; 0 uyarı.

### İB 6.6b notları

- `ArtworkEditService`, `/items/{id}/artwork` sayfası (öğe ve dizi sayfalarında "Kapaklar" düğmesi), `/api/img/{id}/preview` önizleme ucu, `frame-picker.js` (JS yoksa "Önizle" düğmesi).
- Yükleme 20 MB / 50 MP sınırlı, WebP'ye yeniden kodlanır, `Uploads\artwork` altına yazılır. Geçici dosya `Cache\tmp` altında, her durumda silinir.
- **Atlanan (düşük etki):** kişi fotoğrafları; gerçek tarayıcı doğrulaması (servis ve sayfa testleri yeterli görüldü).
- **Testler:** `ArtworkEditServiceTests` (4), web sayfa/önizleme yetki testi (1), erişim rota listesine 2 rota.
- Test sonucu: 1220 test; 1219 başarılı, 1 atlandı; 0 uyarı.


### İB 6.7 notları

- **Kullanıcı kararları:** öğe yaş sınırı yetkisi metadata düzenlemeyle aynı (FamilyAdmin erişebildiği kütüphanelerde); eşleşmemiş sayfası listele + düzenle + "Eşleşti" (film türüne dönüştürme yok).
- Yaş sınırı: düzenleme sayfasında alan (kilitli), toplu düzenlemede "ayarla (kod)" / "kaldır". Kütüphane varsayılanı kütüphane ayarlarında (yalnızca yönetici).
- `/libraries/unmatched` (yalnızca SuperAdmin/Admin; Kütüphaneler sayfasında bağlantı), en fazla 500 satır. Migration `P6_7_Unmatched` (kısmi indeks).
- **Atlanan (düşük etki):** NFO `<mpaa>` → yaş sınırı eşlemesi (biçimler ülkeye göre değişir), öğe sayfasında "eşleşmedi" rozeti, tarayıcı doğrulaması.
- **Testler:** `UnmatchedMediaServiceTests` (2), `MetadataEditServiceTests` (+1), `LibraryServiceTests` (+1), web (+1).
- Test sonucu: 1225 test; 1224 başarılı, 1 atlandı; 0 uyarı.

### İB 6.8 notları

- `docs/Media-Processing.md` (yeni): işlem sırası, FFmpeg, metadata önceliği, görsel kaynakları, kare seçimi, elle değiştirme, önbellek. `Media-Naming.md`: "Tarama nasıl çalışır" bölümü.
- **Seed aracı (Risks P12):** `tests/MediaManager.Testing/ScaleSeed.cs`; dosyasız sentetik kayıtlar (film, dizi/sezon/bölüm, dosya + probe, tür, etiket, kişi). Fotoğraflar Phase 8'de eklenecek.
- `ScaleSeedTests`: küçük ölçekli doğruluk testi her çalıştırmada; hedef ölçek ölçümü `MM_SCALE_TESTS=1` ile.
- **Hedef ölçek ölçümü (2026-12-01, geliştirme makinesi, 63.000 öğe, seed 16 sn):**
  - Kütüphane, 10.000 filmin tümü: en kötü **6.402 ms** (hedef p95 < 300 ms, Risks §2.1) — **hedefin çok üstünde**.
  - Kütüphane türe göre: 1.019 ms. Dizi ayrıntısı: 147 ms. Filtreler: 103 ms. Son eklenenler: 4 ms. Film ayrıntısı: 2 ms.
  - Neden: kütüphane sayfası sayfalamasızdı. Kullanıcı onayıyla İB 6.9 olarak düzeltildi.
- Test sonucu: 1227 test; 1225 başarılı, 2 atlandı (FFmpeg dışı 1, ölçek ölçümü 1); 0 uyarı.

### İB 6.9 notları

- **Sayfalama:** `MediaQueries.GetLibraryPageAsync` (60 öğe, `?page=N`, aralık dışı sayfa son sayfaya çekilir). Önce sayfanın kimlikleri seçilir, kart projeksiyonu yalnızca onlar için çalışır. Ortak `Pager` bileşeni (düz bağlantılar, JS yok); filtre ve toplu düzenleme kipi korunur. Toplu düzenleme geçerli sayfadaki öğelere uygulanır.
- **İndeks:** ölçümde dizi kütüphanesi 1. sayfası 4,5 sn sürdü. `EXPLAIN QUERY PLAN`: "öğenin mevcut dosyası var mı" alt sorgusu `IX_MediaFile_State` ile bütün mevcut dosyaları tarıyordu. `IX_MediaFile_MediaItemId` yerine (MediaItemId, State) (migration `P6_9_FileItemStateIndex`).
- **Ölçüm sonrası (63.000 öğe, en kötü / 5):** film 1. sayfa 19 ms, son sayfa 46 ms, türe göre 21 ms, dizi kütüphanesi 1. sayfa 163 ms, filtreler 172 ms, dizi ayrıntısı 2 ms (önce 221 ms). Hepsi Risks §2.1 hedefinin (300 ms) altında; HTTP üzerinden p95 ölçümü Phase 11'de.
- **Atlanan:** tarayıcı doğrulaması (standart Bootstrap sayfalama; web testi kapsıyor).
- Test sonucu: 1229 test; 1227 başarılı, 2 atlandı; 0 uyarı.

## Phase 7 — Playback

**Önkoşul (2026-12-01, kullanıcı):** NVIDIA sürücüsü güncellendi (621.47, RTX 5070 Laptop).

| İB | İçerik | Durum |
|---|---|---|
| 7.1 | Oynatıcı arayüzü: özel kontroller, klavye, tam ekran, PiP, hız, bölüm işaretleri, gizlenen kontroller | ✔ (49c2570) |
| 7.2 | İstemci profili + oynatma kararı + gerekçe kaydı | ✔ (4a3ffcb) |
| 7.3 | Altyazılar (WebVTT, harici, zaman kaydırma) | ✔ (4d66bac) |
| 7.4 | HLS oturumları, DirectStream, hls.js | ✔ (ffe97b5) |
| 7.5 | Transcoding (libx264 / NVENC) | ✔ (158bbe6) |
| 7.6 | Ses parçası değiştirme | ✔ (cc62447) |
| 7.7 | Otomatik sonraki bölüm, intro/outro atlama | ✔ (83b3324) |
| 7.8 | Aktif yayınlar, `docs/Transcoding.md` | ✔ |

### İB 7.1 notları

- `/play/{id}?file=` tam ekran sayfa (`PlayerLayout`), `player.js`; içerik sayfasındaki gömülü video yerini "Oynat / Devam et" düğmesine bıraktı. Ana sayfa "Devam Et" ve dizi oynat düğmeleri doğrudan oynatıcıya gider.
- Bölüm işaretleri: `Chapter` (Database-Design'daki tasarım), ffprobe `-show_chapters`, migration `P7_1_Chapters`. En fazla 500 işaret, başlık 200 karakter. Türkçe arayüzde "Sahneler" (Bölüm = dizi bölümü).
- **Bilinen sınır:** mevcut dosyaların bölüm işaretleri dosya değişince (yeniden analiz) gelir; toplu yeniden analiz komutu yok (düşük etki, atlandı).
- Tarayıcının oynatamadığı biçimde (MKV/HEVC vb.) anlaşılır hata gösterilir; dönüştürme İB 7.2–7.5.
- **Tarayıcı doğrulaması (Edge, gerçek uygulama, 2:30 H.264 + 3 bölüm):** özel kontroller açıldı, işaretler %0 / %26,7 / %60, liste "Açılış 0:00 | Orta 0:40 | Final 1:30"; → +10 sn, Space oynat/duraklat (etiket değişir), M sessiz (hatırlanır), bölüme tıklama 1:30, hız 1,5×, Esc paneli kapatır, oynatırken 3 sn sonra kontroller gizlenir (opacity 0) ve fare hareketiyle döner. Tek 404 `favicon.ico` (tarayıcının kendi isteği, oynatıcıyla ilgisiz).
- **Testler:** ayrıştırıcı (+1), domain (+1), oynatıcı sayfası ve erişim (MediaPages, AccessControl, ProgressApi güncellendi).
- Test sonucu: 1231 test; 1229 başarılı, 2 atlandı; 0 uyarı (ilk tam çalıştırmada eski ProgressApi beklentisi düzeltildi, sınıf yeniden çalıştırıldı).

### İB 7.2 notları

- `player.js`: `canPlayType` ile kapsayıcı/codec ölçümü (10 bit ayrı anahtar), `sessionStorage` önbelleği; `POST /api/playback/{itemId}/start` (`X-MM-Request`, erişim filtresi). DirectPlay ise oynatır; değilse akışı durdurur ve gerekçeleri kullanıcının dilinde listeler (akış İB 7.4–7.5).
- `PlaybackDecisionService` (saf kod, Architecture §6.7 kuralları) + `PlaybackStartService` (dosya seçimi, sınırlar, gerekçe logu). Video sayfa açılınca yüklenmez (`preload="none"`), karar beklenir.
- Kullanıcı sınırları: `ApplicationUser.CanTranscode` ve `MaxStreamingBitrate` (kbps) artık `AccessProfile` → `UserAccessContext` ile karara gelir. Yönetim ekranında düzenlenmesi İB 7.5'te.
- Ek kurallar (Architecture'da yoktu): yalnızca ses olan dosya doğrudan veya hiç (v1'de ses dönüştürme yok); analiz edilmemiş dosya doğrudan denenir; dönüştürme izni yoksa DirectStream yine serbest (video yeniden kodlanmaz).
- **Tarayıcı doğrulaması (Edge):** profil `mp4, webm, matroska` / `h264, h264-10, av1, av1-10, vp9, vp9-10` / `aac, mp3, opus, flac, vorbis`; HEVC ve AC-3 "no". MP4 → DirectPlay ve oynar; MKV H.264 + AC-3 → DirectStream, akış durur, "Tarayıcı bu ses biçimini oynatamıyor." gösterilir; kararlar logda.
- **Testler:** karar matrisi (12), API (2: yerelleştirilmiş gerekçe, izin, 404, başlık), erişim rota listesi.
- Test sonucu: 1245 test; 1243 başarılı, 2 atlandı; 0 uyarı.

### İB 7.3 notları

- Gömülü metin ve harici altyazılar ilk istekte FFmpeg ile WebVTT'ye çevrilir, önbellekte saklanır; kaynak dosya değişince yeniden çevrilir, eski sürüm silinir. İstek iptal edilse de çeviri tamamlanır.
- **Türkçe karakter kodlaması:** harici dosya UTF-8 (veya BOM'lu) değilse CP1254 ile okunur (`MediaManager:Subtitles:FallbackEncoding`). Gerçek FFmpeg testiyle doğrulandı.
- Oynatıcı: altyazı listesi (dil adı, başlık, zorunlu, işitme engelliler, harici notu), görüntü tabanlılar devre dışı ("görüntü · dönüştürme gerekir", İB 7.5), CC düğmesi ve C, zaman kaydırma ±10 sn.
- **Bilinen sınır:** gömülü altyazı çevirisi bütün dosyayı okur (MKV'de altyazı paketleri dağınıktır); büyük dosyada ilk açılış onlarca saniye sürebilir, sonrası önbellekten. ASS/SSA biçimlendirmesi düz metne indirgenir (P0 §7).
- **Tarayıcı doğrulaması (Edge):** zorunlu Türkçe gömülü parça kendiliğinden seçildi ve oynatırken göründü; +1 sn kaydırma cue'yu 1 → 2 sn taşıdı, harici parçaya geçişte korundu; CP1254 harici dosyada "Çağrı, ğüşıöç" doğru; Sıfırla ve C aç/kapa çalıştı. İlk denemede altyazı kontrol çubuğunun altında kalıyordu → cue'lar 4 satır yukarı alındı.
- **Testler:** gerçek FFmpeg (3: CP1254, gömülü çıkarma, UTF-8 algılama), servis (3: önbellek ve yeniden çeviri, erişim/görüntü/boyut, başarısız çeviri), web (1), erişim rota listesi (+2).
- Test sonucu: 1252 test; 1250 başarılı, 2 atlandı; 0 uyarı.

### İB 7.4 notları

- DirectStream artık oynuyor: MKV/uyumsuz ses → FFmpeg remux (video kopya, ses gerekirse AAC) → fMP4 HLS → hls.js 1.7.4 light (depoda, Apache-2.0, `Third-Party-Licenses.md`).
- **ADR-0019 güncellemesi (kullanıcı onayladı, 2026-12-02):** sarma üretilmiş aralığın dışındaysa yeni oturum + istemci tarafı zaman kayması (kopyalanan videoda sabit segment ızgarası mümkün değil). Ayrıntı ADR'de.
- Oturum güvenliği: dosyalar yalnızca sahibine, ad kalıbı `index.m3u8 | init.mp4 | seg_N.m4s`; heartbeat 10 sn, 60 sn sessizlikte kapanır; sekme kapanınca `stop`; Job Object; başlangıçta artık dizinler silinir.
- **Gerçek FFmpeg ile bulunan hata:** FFmpeg `init.mp4`'ü oturum dizinine değil çalışma dizinine yazıyordu → süreç oturum dizininde çalıştırılıyor (`ProcessRunner` çalışma dizini parametresi), çıktı adları göreli.
- **Tarayıcı doğrulaması (Edge, 10 dk MKV H.264 + AC-3):** hls.js MediaSource ile oynadı (ses AAC); → ve %80'e sarma; sayfadan çıkınca oturum kapandı ve dizin silindi; yeniden açınca oturum kaldığı yerden (8:06) başladı, ekran 8:06 gösterdi; geriye (%10) sarmada yeni oturum, ekran 1:05; tarayıcı zorla kapatılınca oturumlar 60 sn sonra kapandı, dizinler silindi, FFmpeg süreci kalmadı. İlk denemede iki hata bulundu ve düzeltildi: modül yolu (`import()` göreli adres) ve HLS'ye geçerken doğrudan adresin bırakılmaması.
- **Bilinen sınır / atlanan:** sunucu süreci zorla öldürülünce yetim FFmpeg kalmadığı (Job Object) bu İB'de ayrıca denenmedi (Phase 2'de doğrulanan mekanizma); Transcode kararı hâlâ "dönüştürme gerekir" mesajı gösterir (İB 7.5).
- **Testler:** oturum yöneticisi (4: gerçek remux ve sahiplik, argümanlar, sınırlar, süpürme ve artıklar), API (DirectStream oturumu), erişim rota listesi (+3).
- Test sonucu: 1256 test; 1254 başarılı, 2 atlandı; 0 uyarı.

### İB 7.5 notları

- Transcode oturumları: NVENC (CUDA çözme) veya libx264; NVENC başlamazsa libx264'e otomatik geri düşme. Kalite profilleri (Orijinal, 1080p/720p/480p) ve oynatıcıda "Kalite" bölümü; "Otomatik"e dönünce dosya doğrudan oynatılabiliyorsa HLS bırakılır.
- Eşzamanlı dönüştürme sınırı 2 (`MaxTranscodes`); görüntü tabanlı altyazı (PGS vb.) seçilebilir ve videoya gömülür.
- Kullanıcı düzenleme ekranı: "Dönüştürmeye izin ver" ve "Akış bit hızı sınırı" (Sınırsız, 20/10/4/1,5 Mbps). Yeni hesap ve davetler varsayılanla açılır (izinli, sınırsız).
- **Tarayıcı doğrulaması (Edge, RTX 5070 / NVENC):** H.264 MP4 doğrudan (1280×720) → 480p seçilince NVENC ile 854×480, konum korunarak (0:15) → "Otomatik" ile yeniden doğrudan 1280×720 (0:21), oturum kapandı. HEVC 10 bit 1080p + E-AC-3 MKV → NVENC ile 1920×1080, 480p ve geri. Sunucu dönüştürme sürerken zorla kapatıldı → yetim FFmpeg kalmadı (Job Object; 7.4'te açık kalan madde).
- **Atlanan / bilinen sınır:** görüntü altyazı gömme gerçek dosyayla denenmedi (FFmpeg PGS üretemiyor, TestVideo'da PGS yok; argümanlar testli). NVENC → libx264 geri düşmesi gerçek hatayla denenmedi (encoder sırası testli). HDR → SDR tone mapping oynatmada yok (Architecture: v1 dışı).
- **Testler:** profil seçimi (16), argümanlar (NVENC/libx264, ölçek, gömme, anahtar kare), gerçek libx264 HEVC 10 bit → H.264 HLS, dönüştürme sınırı, kullanıcı ekranı (1), oynatıcı işaretlemesi.
- Test sonucu: 1276 test; 1274 başarılı, 2 atlandı; 0 uyarı.

### İB 7.6 notları

- Ses parçası paneli (dil · başlık, codec ve kanal); varsayılan dışındaki parça → DirectStream (yeni gerekçe `AudioTrackNotDefault`), kaldığı yerden.
- **Son seçimler bu tarayıcıda hatırlanır** (`localStorage`: ses dili, altyazı dili veya "kapalı"). Hesap bazlı saklama veri modeli değişikliği gerektirdiği için yapılmadı; istenirse sunucuya taşınabilir.
- **Tarayıcı doğrulaması (Edge, MP4: Türkçe varsayılan + İngilizce ses, Türkçe altyazı):** açılışta Türkçe ses + Türkçe altyazı, doğrudan oynatma; İngilizce seçilince DirectStream (log: `AudioTrackNotDefault`); altyazı kapatıldı; sayfa yeniden açılınca İngilizce ses ve kapalı altyazıyla başladı. Kapalı seçeneğinin yeniden açılışta işaretli görünmemesi düzeltildi (bu düzeltme tarayıcıda yeniden denenmedi).
- **Testler:** karar matrisi (varsayılan dışı parça), web (ses listesi ve DirectStream kararı).
- Test sonucu: 1277 test; 1275 başarılı, 2 atlandı; 0 uyarı.

### İB 7.7 notları

- `MediaSegment` (Database-Design tasarımı; migration `P7_7_MediaSegments`), `MediaSegmentService` (yetki K2, sezona uygulama yalnızca işaretsiz ve yeterince uzun bölümlere), `/api/segments` uçları.
- Oynatıcı: atla düğmesi (intro/özet/jenerik), sıradaki bölüm kartı (outro başında, yoksa bölüm sonunda; 10 sn geri sayım, Şimdi oynat, İptal), düzenleyiciler için işaretleme bölümü.
- **Tarayıcı doğrulaması (Edge, 2 bölümlük dizi):** intro 0:03–0:08 ve outro 0:30–son işaretlendi, "sezona uygula" ile 2. bölüme de yazıldı ("Kaydedildi (2 dosya)"); intro içinde "İntro'yu atla" → 9,3 sn; outro'da kart ve geri sayım → 2. bölüm açıldı ve oynadı; son bölümde kart yok. **Bulunan ve düzeltilen hatalar:** (1) outro işaretlenirken konum outro içindeydi ve geri sayım başladı, geri sarınca da sürdü → panel açıkken kart açılmaz, outro başından geri sarılınca kapanır; (2) "Atla" düğmesi alt kontrol çubuğunun saydam alanının altında kalıyordu → z-index; (3) outro'nun son yarım saniyesinde kart kapanıyordu → yalnızca outro başından önceye sarılınca kapanır.
- **Atlanan:** otomatik intro algılama (P0: sonraki sürüm); "İptal" düğmesi tarayıcıda ayrıca denenmedi.
- **Testler:** işaretleme servisi (3), sıradaki bölüm sırası (1), web uçları ve atla düğmesi işaretlemesi (1), erişim rota listesi (+2).
- Test sonucu: 1282 test; 1280 başarılı, 2 atlandı; 0 uyarı.

### İB 7.8 notları

- `PlaybackMonitor` + `ActiveStreamsService` + `/admin/streams` (kullanıcı menüsünde "Aktif yayınlar", yalnızca SuperAdmin/Admin). `docs/Transcoding.md` (yöntemler, kalite, hesap ve sunucu ayarları, NVENC, altyazı/ses, bilinen sınırlar, sorun giderme).
- Eski metin düzeltildi: oynatıcı hata metni hâlâ "dönüştürme sonraki sürümde gelecek" diyordu.
- **Testler:** izleyici (2), sayfa (yalnızca yönetici, karar ve gerekçe görünür). Basit sunucu tablosu olduğu için tarayıcı doğrulaması yapılmadı (çalışma düzeni kararı).
- Test sonucu: 1285 test; 1283 başarılı, 2 atlandı; 0 uyarı.

### Phase 7 kabul kriterleri (2026-12-02)

| # | Kriter | Durum | Kanıt |
|---|---|---|---|
| 1 | Test matrisi tarayıcıda (MP4/MKV/HEVC 10 bit, çoklu ses, SRT/ASS/PGS; Chrome, Edge, mobil) | Kısmen | Edge masaüstünde MP4 doğrudan, MKV H.264+AC-3 doğrudan akış, HEVC 10 bit dönüştürme (NVENC), çoklu ses, SRT (gömülü/harici) doğrulandı. **Kullanıcı kontrolü:** Chrome ve bir mobil tarayıcı; ASS ve PGS gerçek dosyayla (FFmpeg PGS üretemiyor, TestVideo'da yok) |
| 2 | Gerekçe loglanır ve aktif yayınlarda görünür | ✔ | İB 7.2 log, İB 7.8 sayfa testi |
| 3 | NVENC yokken libx264'e geçiş | Kısmen | NVENC olmayan makinede libx264 seçimi ve zorlanmış libx264 ile gerçek dönüştürme testli; çalışırken NVENC hatasında geri düşme yalnızca encoder sırası testiyle |
| 4 | Dönüştürmede sarma < 4 sn; sekme kapanınca 60 sn içinde temizlik | ✔ | HEVC 1080p NVENC: %85, %25, %60 sarma ~1,2 sn (yeni oturum); İB 7.4 temizlik |
| 5 | Sunucu ölünce yetim FFmpeg yok | ✔ | İB 7.5 |
| 6 | Sınır aşılınca anlaşılır mesaj | ✔ | `MaxTranscodes=0` ile "Sunucu şu anda meşgul; birkaç dakika sonra yeniden deneyin." |
| 7 | Altyazı kaydırma ±10 sn | ✔ | İB 7.3 |
| 8 | Sıradaki bölüm geri sayımı, iptal | ✔ | İB 7.7 (iptal düğmesi tarayıcıda ayrıca tıklanmadı) |
| 9 | Oynatıcı klavyeyle kullanılabilir | ✔ | İB 7.1 kısayollar; panel seçenekleri düğme (Tab ile erişilir) |
## Phase 8 — Photo Gallery

**Kararlar (2026-12-02, kullanıcı; ADR-0020 güncellemesi):** `view` görseli ilk açılışta üretilir, arka planda yalnızca `grid`; sanal albüm yok.

| İB | İçerik | Durum |
|---|---|---|
| 8.1 | `Photo` öğesi, `PhotoMetadata`, `MediaItem.DateTaken` (migration `P8_1_Photos`), tarama, EXIF (MetadataExtractor 2.9.3) | ✔ |
| 8.2 | SkiaSharp: EXIF yönü, küçültülmüş çözme, `grid` (arka plan) ve `view` (ilk açılış) WebP, GIF ilk kare, desteklenmeyen biçim | ✔ |
| 8.3 | Zaman çizelgesi (keyset, yapışkan ay başlıkları) ve albümler (klasör) | ✔ |
| 8.4 | Görüntüleyici `gallery.js`: klavye, kaydırma, yakınlaştırma, EXIF paneli, slayt gösterisi, orijinali indirme | ✔ (tarayıcıda denenmedi) |
| 8.5 | Galeri videoları, "Bu gün geçmişte", `docs/Photos.md` | ✔ |

### Phase 8 notları

- Çalışma düzeni gereği 8.1–8.5 tek iş biriminde yapıldı. Ayrıntı: [Photos.md](Photos.md).
- Hat: tarama → `PhotoExifBatch` (yalnızca Photos kütüphanesinde) → `ProbeBatch` (galeri videoları). Fotoğraflar FFprobe, NFO/yerel metadata ve video kapak hattından çıkarıldı; işlendi bilgisi `MediaFile.ProbedAt` alanında. Kullanılmayan `JobKind.PhotoThumbnailBatch` kaldırıldı.
- `DateTaken` ve `TakenAtLocal` saat dilimsiz yerel zamandır (`LocalDateTimeConverter`; ADR-0010).
- Yeni uçlar: `/photos/{id}`, `/photos/{id}/albums`, `/api/photos/{id}/view`, `/api/photos/{id}/info`; orijinal `/api/stream/{fileId}` (görsel içerik türleri eklendi). Hepsi erişim filtresinden geçer ve rota listesinde.
- Fotoğraf kütüphanesinin menü bağlantısı galeriye gider; kütüphane sayfası yönetim için kalır ("Galeriyi aç").
- Galeri videosu ve fotoğraf başlığı dosya adının kendisidir (`VID_0001`).
- **Ortam (2026-12-06):** `dotnet-ef` yeniden kuruldu (kullanıcı). FFmpeg bu makinede `C:\FFmpeg\bin` altında **bulunamadı**; FFmpeg testleri (24) atlanıyor.
- **Atlanan / kullanıcı kontrolü:** görüntüleyici tarayıcıda denenmedi (klavye, kaydırma, yakınlaştırma, slayt); 100.000 kayıtlık zaman çizelgesi ölçümü Phase 11 performans işine bırakıldı.
- **Testler:** adlandırma (+6), tarayıcı (Photos kütüphanesi), işleme servisi (2), EXIF yönü 1–8 + 100 MP bellek + görüntü önbelleği + bozuk dosya (11), galeri erişimi ve yaş sınırı (3), rota listesi (+4).
- Test sonucu: 1307 test; 1281 başarılı, 26 atlandı (FFmpeg yok); 0 uyarı.

### Phase 8 kabul kriterleri

| # | Kriter | Durum |
|---|---|---|
| 1 | EXIF yönü 1–8 doğru | ✔ `SkiaPhotoImagingTests` |
| 2 | 100 MP işlenirken bellek artışı < 500 MB | ✔ aynı test sınıfı |
| 3 | 100.000 kayıtta p95 < 300 ms | Açık — Phase 11.1 ölçümü |
| 4 | HEIC/RAW listelenir, hata üretmez | ✔ işleme testi |
| 5 | Erişim ve ebeveyn kuralları videolarla aynı | ✔ `GalleryAccessTests` + rota listesi |

## Phase 9 — Advanced Features

| İB | İçerik | Durum |
|---|---|---|
| 9.1 | FTS5 `search_index` (migration `P9_1_Search`), artımlı güncelleme, `/search` sayfası, üst çubukta arama | ✔ |
| 9.2 | Favoriler, izleme listesi, izleme geçmişi (migration `P9_2_UserLists`) | ✔ |
| 9.3 | Bildirim zili (Interactive Server adası), `/notifications`, canlı sinyal | ✔ (tarayıcıda denenmedi) |
| 9.4 | Yerel öneriler ("Senin için" şeridi) | ✔ |
| 9.5 | Arka plan işleri ekranı (canlı, iptal, yeniden deneme, hata ayrıntısı) | ✔ (tarayıcıda denenmedi) |

### İB 9.1 notları

- İndeks: `search_index(item_id, kind, library_id, text)` tablosu, `unicode61 remove_diacritics 2` ile. Metin `TextFolding.Fold` ile katlanır (ADR-0021). İçerik: başlık, özgün başlık, yıl, kişiler, türler, etiketler; fotoğraflar ve galeri videoları için klasör adları da eklenir.
- Güncelleme: `SearchIndexInterceptor` kayıttan sonra değişen öğelerin satırlarını yeniden yazar. Başlangıçta indeks boşsa yeniden kurulur.
- Sorgu: Kullanıcı girdisi sözcüklere bölünür ve her sözcük tırnak içinde öneklenir (`"x"*`); FTS5 işleçleri devre dışı kalır. Eşleşmeler `MediaAccess` ile kesiştirilir.
- Atlanan: 170.000 öğede p95 ölçümü (kabul 2) Phase 11'e kaldı. Arama sayfası tarayıcıda denenmedi.
- Test sonucu: 1326 test; 1300 başarılı, 26 atlandı (FFmpeg yok); 0 uyarı.

### İB 9.2 notları

- `UserItemData` artık şu alanları da tutar: `IsFavorite`/`FavoriteAddedAt`, `InWatchlist`/`WatchlistAddedAt`. Migration `P9_2_UserLists` üç kısmi indeks ekler: favoriler, izleme listesi, geçmiş. Aynı sütunları kullanan "Devam Et" indeksi korunsun diye indeksler adlandırılmış olarak tanımlandı.
- `UserListService`:
  - Ekleme ve çıkarma yalnızca kullanıcının görebildiği filme, diziye, bölüme ve videoya yapılabilir.
  - Listeler en son eklenen önce sıralanır, en fazla 500 öğe gösterilir.
  - Geçmiş `LastPlayedAt` alanına göre, sayfa başına 60 öğe gösterilir.
  - Erişimi sonradan kalkan öğe listede kalır ama gösterilmez.
- Arayüz:
  - İçerik ve dizi sayfalarında `ListButtons` var: JavaScript kullanmayan form, `aria-pressed` ile.
  - Yeni sayfalar: `/favorites`, `/watchlist`, `/history`; kenar menüsünde bağlantıları var.
- Mobilde liste bağlantıları "Kütüphaneler" panelinin altında. Atlanan: tarayıcı kontrolü.
- Test sonucu: 1330 test; 1304 başarılı, 26 atlandı (FFmpeg yok); 0 uyarı.

### İB 9.3 notları

- Bildirim zili üst çubuktadır ve uygulamanın ilk Interactive Server adasıdır (ADR-0023 uygulama notu). Okunmamış sayısı rozette gösterilir. Açılır liste en yeni 8 kaydı gösterir ve "tümünü okundu işaretle" düğmesi içerir. Menü durumunu Blazor yönetir: Escape ile kapanır, Bootstrap JS kullanılmaz.
- Canlı güncelleme: `NotificationNotifier` (tekil) sinyalini şu durumlar tetikler: yeni cihaz girişi (`SessionService`), kaynak durumu (`SourceHealthService`) ve okundu işaretleme.
- `/notifications` sayfası en yeni 100 kaydı listeler; "tümünü okundu işaretle" formu vardır. Metin, okunduğu anda kullanıcının diliyle üretilir. Anahtar bilinmiyorsa veya argümanlar eksikse genel bir metin gösterilir.
- Güvenlik: `/_blazor` için oturum zorunludur (yeni ara katman ve test).
- **Atlanan / kullanıcı kontrolü:** Canlı güncelleme (websocket circuit, CSP `connect-src 'self'`) tarayıcıda denenmedi. Otomatik testler yalnızca ön çizimi ve bağlantı anlaşmasını (negotiate) doğrular. Eski bildirimlerin temizlenmesi (saklama süresi) yapılmadı.
- Test sonucu: 1334 test; 1308 başarılı, 26 atlandı (FFmpeg yok); 0 uyarı.

### İB 9.4 notları

- `RecommendationService.GetForYouAsync` ana sayfaya "Senin için" şeridini ekler.
  - **Tat profili:** Kullanıcının izlediği, yarıda bıraktığı veya favoriye eklediği film ve dizilerin türlerinden çıkarılır; bölümlerde dizinin türleri sayılır. Her tür kaç içerikte geçtiğine göre ağırlık alır ve en güçlü 5 tür kullanılır.
  - **Adaylar:** Kullanıcının görebildiği ve hiç başlamadığı film ve diziler. Bir dizinin herhangi bir bölümü oynatılmışsa dizi aday olmaz.
  - **Sıralama:** Önce eşleşen türlerin ağırlık toplamı, sonra eklenme tarihi (yeni önce).
  - İzleme verisi yoksa şerit gösterilmez. Dışarıya istek yoktur.
- Atlanan: "X'i izlediğin için" gibi açıklamalı öneriler, kişi ve etiket tabanlı benzerlik.
- Test sonucu: 1337 test; 1311 başarılı, 26 atlandı (FFmpeg yok); 0 uyarı.

### İB 9.5 notları

- `/admin/jobs` (SuperAdmin ve Admin) bir Interactive Server sayfasıdır.
  - Son 100 iş listelenir; çalışan ve bekleyenler önce gelir. Filtreler: tümü, etkin, sorunlu.
  - Her satırda ilerleme çubuğu, ilerleme mesajı, deneme sayısı ve açılır hata ayrıntısı (`<details>`) bulunur.
  - Sinyal gelince liste sayfa yenilemeden güncellenir. Kullanıcı menüsünde "Arka plan işleri" bağlantısı vardır.
  - Hedef adı, kütüphane veya klasörün kütüphanesidir.
- İptal ve yeniden deneme circuit içinde yönetici politikasıyla tekrar denetlenir. İşlem sonucu `aria-live` ile duyurulur.
- `BackgroundJob`: `CanCancel`, `CanRequeue` ve `Requeue()` eklendi. `JobWorker`: iş başına iptal belirteci (`RunningJobs`), yönetici iptalinde iş `Cancelled` olur, sinyaller gönderilir. `JobQueue` kuyruğa alma sinyali üretir.
- Kabul 5: Testte uzun süren bir süreç (FFmpeg kurulu olmadığı için `ping`) çalıştıran iş iptal edildi; iş 10 saniyeden kısa sürede `Cancelled` oldu. Sürecin süreç ağacıyla öldürülmesini `ProcessRunnerTests` doğruluyor.
- **Atlanan / kullanıcı kontrolü:** Canlı güncelleme tarayıcıda denenmedi. Yalnızca kaydedilen ilerleme yansır, yani güncelleme yaklaşık 2 saniye gecikmelidir.
- Test sonucu: 1340 test; 1314 başarılı, 26 atlandı (FFmpeg yok); 0 uyarı.

### Phase 9 kabul kriterleri

| # | Kriter | Durum |
|---|---|---|
| 1 | Türkçe/Almanca katlamalı arama | ✔ `SearchTests` |
| 2 | Arama p95 < 200 ms (170.000 öğe) | Açık — Phase 11 performans ölçümü |
| 3 | Arama erişim ve ebeveyn filtresine uyar | ✔ `SearchTests`, `SearchPageTests` |
| 4 | Tarama ilerlemesi sayfa yenilemeden güncellenir | ✔ `/admin/jobs` (canlı kısım tarayıcıda denenmedi) |
| 5 | İş iptali FFmpeg sürecini sonlandırır | ✔ `JobControlTests` + `ProcessRunnerTests` |


## Phase 10 — Administration

| İB | İçerik | Durum |
|---|---|---|
| 10.1 | Yönetim paneli (`/admin`) ve sunucu bilgisi (`/admin/server`) | ✔ (tarayıcıda denenmedi) |
| 10.2 | Sunucu ayarları (`/admin/settings`, ADR-0034) | ✔ (tarayıcıda denenmedi) |
| 10.3 | Activity/Audit log görüntüleyici, log indirme | ✔ (tarayıcıda denenmedi) |
| 10.4 | Backup (taşınabilir anahtar, T1; ADR-0035) | ✔ (tarayıcıda denenmedi) |
| 10.5 | Restore (bakım modu; ADR-0036) | ✔ (gerçek yeniden başlatma elle denenmedi) |
| 10.6 | Depolama yönetimi, dokümanlar | ✔ (tarayıcıda denenmedi) |

### İB 10.1 notları

- `DashboardService` şunları özetler:
  - İçerik sayıları (film, dizi, bölüm, video, fotoğraf), dosya sayısı ve toplam boyut.
  - Kütüphane, klasör ve kullanıcı sayıları.
  - Erişilemeyen kaynaklar.
  - Son 6 iş ve başarısız iş sayısı.
  - Aktif yayın sayısı `ActiveStreamsService` üzerinden gelir.
- `IServerInfo` (Infrastructure: `ServerInfoProvider`) şunları toplar:
  - Sürüm, çalışma ortamı, işletim sistemi, başlama zamanı.
  - Kestrel'in dinlediği adresler ve yerel IP'ler.
  - Sertifikanın SHA-256 parmak izi (ikişerli gruplar halinde), geçerlilik sonu ve SAN adları. Sertifika yalnızca zaten üretilmişse okunur.
  - FFmpeg yolu, sürümü ve NVENC durumu (nedeniyle birlikte).
  - Veri dizini, veritabanı boyutu (WAL dahil) ve boş disk alanı.
- İki sayfa da Static SSR'dir ve yalnızca SuperAdmin/Admin açabilir. Kullanıcı menüsünde "Yönetim paneli" bağlantısı vardır.
- Test sonucu: 1343 test; 1317 başarılı, 26 atlandı (FFmpeg yok); 0 uyarı.

### İB 10.2 notları

- `/admin/settings` (SuperAdmin ve Admin) şu ayarları içerir:
  - **Oynatma:** devam ve izlendi eşikleri.
  - **Transcoding:** kodlayıcı (otomatik, NVENC, yazılım), eşzamanlı transcoding ve yayın sayısı, kullanıcı başına yayın sayısı, en az boş disk.
  - **Görsel üretimi:** kapak karesinin konumu.
  - **Tarama:** kayıp dosyaların saklanma süresi, arka plan taraması.
- Yöneticilere 2FA zorunluluğu (güvenlik ayarı) kullanıcılar sayfasında kalır.
- Kayıt ve yeniden yükleme düzeni ADR-0034'tedir: `DatabaseSettingsSource` ve `IOptionsMonitor` tüketicileri. Arka plan taraması ayarı yeniden başlatmada uygulanır. Her kayıt audit kaydı üretir.
- Panelde "Sunucu ayarları" bağlantısı vardır.
- Atlanan: kullanıcı bazlı transcoding izni ve en yüksek bit hızı zaten kullanıcı düzenleme sayfasında. Kalite profilleri kodda sabit kaldı (ADR-0019); ekrandan düzenlenmez.
- Test sonucu: 1355 test; 1329 başarılı, 26 atlandı (FFmpeg yok); 0 uyarı.

### İB 10.3 notları

- `/admin/audit` (SuperAdmin ve Admin):
  - Filtreler: kategori (eylem öneki), kullanıcı ve tarih aralığı (sunucunun yerel günü).
  - Liste en yeni kayıt önce, sayfa başına 50 kayıt (`AuditQueries`). Ayrıntı JSON'u açılır kutuda gösterilir.
- Log dosyaları aynı sayfada listelenir.
  - `GET /admin/logs/{name}` yalnızca `mm-yyyyMMdd(_NNN).log` kalıbına uyan ve log dizininde bulunan dosyayı sunar.
  - İstemci yol göndermez. Yazılmakta olan dosya da okunur.
- Audit kapsamı genişletildi: kütüphane silme (`library.deleted`), klasör çıkarma (`library.folder.removed`) ve rol değişikliği (`user.role.changed`) artık kayıt üretir.
  - Oturumsuz çağrıda (ör. testlerde) aktör "System" olur.
- Bağlantılar panelde ve kullanıcı menüsünde.
- Atlanan: ayrı bir "etkinlik" ekranı yapılmadı. Oturum ve yönetim olayları audit listesinde, oynatma geçmişi `/history` sayfasında, etkin yayınlar `/admin/streams` sayfasında görünür.
- Test sonucu: 1358 test; 1332 başarılı, 26 atlandı (FFmpeg yok); 0 uyarı.

### İB 10.4 notları

- `/admin/backup` (SuperAdmin ve Admin) şunları içerir:
  - Hassas veri uyarısı.
  - "Yedek al" düğmesi (arka plan işi; ilerleme `/admin/jobs` sayfasında).
  - Yedek parolası: belirleme, değiştirme, kaldırma.
  - Zamanlama ve saklama ayarları: dizin, son N, aralık (saat).
  - Yedek geçmişi.
- Biçim ve kararlar ADR-0035'tedir:
  - Tek zip: `VACUUM INTO` anlık görüntüsü, `appsettings.Local.json`, `keys/`, `uploads/`, manifest ve parola belirlenmişse `portable-key.json` (PBKDF2-SHA256 600k + AES-256-GCM).
  - Önce anlık görüntü, sonra bitmiş zip `integrity_check` ile doğrulanır.
- Yeni tablo `BackupRecord` (migration `P10_4_BackupRecords`).
- Varsayılanlar: zamanlanmış yedek 24 saatte bir, son 7 yedek saklanır.
- Yedek dizini kütüphane klasörünün içinde veya üstünde olamaz.
- Audit kayıtları: `backup.created`, `backup.failed`, `backup.settings.changed`, `backup.password.set`, `backup.password.cleared`.
- Testler: taşınabilir anahtarın parolayla çözülmesi, yanlış parolanın reddi, kesik ve bozuk yedeğin doğrulamada reddi, saklama, zamanlama, ayar ve parola doğrulaması, sayfa.
- Atlanan:
  - Yedeği tarayıcıdan indirme yok; dosya sunucu diskinde kalır.
  - Elle "yeniden doğrula" düğmesi yok; doğrulama her yedekte otomatik yapılır, restore öncesinde de yapılacak.
- Test sonucu: 1366 test; 1340 başarılı, 26 atlandı (FFmpeg yok); 0 uyarı.

### İB 10.5 notları

- `/admin/backup` sayfasında "Geri yükle" bölümü vardır; yalnızca SuperAdmin görür ve kural servis katmanında da uygulanır.
  - Yedek dizinindeki yedekler listelenir. Başka bilgisayardan getirilen yedek bu dizine kopyalanır.
  - Yedek parolası alanı ve 2FA sıfırlama onayı vardır.
- Akış ADR-0036'dadır:
  1. Doğrulama: bütünlük, şema sürümü, parola, anahtarların bu makinede açılıp açılmadığı.
  2. Bakım modu (503 ve kendini yenileyen sayfa) ve geri yükleme öncesi yedek.
  3. `Data\restore\` klasörüne hazırlık.
  4. Yeniden başlatma.
  5. Açılışta dosyaların yerine konması (veritabanı açılmadan; anahtarlar birleştirilir).
  6. Migration'lardan sonra sonlandırma: `PreRestore` kaydı, `backup.restored` audit kaydı ve gerekirse herkesin 2FA'sının sıfırlanması.
- Yeniden başlatma:
  - Konsolda aynı komutla yeni pencere açılır; yeni süreç eskisinin kapanmasını bekler.
  - Hizmet modunda süreç 75 çıkış koduyla kapanır. Kurtarma ayarı Phase 11'de install.ps1 ile yapılacak.
- Testler:
  - Aynı makinede geri yükleme: veri, yüklemeler ve 2FA verisi korunur.
  - Başka makine (yedekteki DPAPI blokları bozularak taklit edilir): parolayla anahtarlar yerel olarak yeniden korunur ve eski 2FA sırrı çözülür; parolasız senaryoda herkesin 2FA'sı sıfırlanır.
  - Yarım kalmış hazırlık atılır; kalıp dışı adlar çözülmez.
  - Servis kuralları; hazırlık hatasında bakım modu kapanır.
  - Bakım sayfası 503 döner; bölüm yalnızca SuperAdmin'e görünür.
- Düzeltme (İB 10.4 açığı): anahtar XML'indeki `encryptedSecret` öğesi Data Protection ad alanındadır. Denetim ve yeniden koruma bu ad alanıyla yapılır.
- Açık: konsolda gerçek yeniden başlatma ve hizmet modu elle denenmedi. Roadmap'teki "bakım sayfası ve kendini toparlama" kriteri bu yüzden açık kaldı.
- Test sonucu: 1371 test; tam çalıştırmadan sonra düzeltilen tek test (bakım sayfası metni) yeniden çalıştırıldı ve geçti; 26 atlandı (FFmpeg yok); 0 uyarı.

### İB 10.6 notları

- `/admin/storage` (SuperAdmin ve Admin):
  - Alan kullanımı: veritabanı, kapak, fotoğraf, altyazı ve diğer önbellek, geçici dönüştürme, yüklemeler, yedekler, loglar ve diskteki boş alan.
  - "Bakımı şimdi çalıştır" düğmesi, günlük bakım işini hemen kuyruğa alır.
- Günlük bakım işi genişletildi (`IStorageMaintenance`):
  - Karşılığı olmayan önbellek klasörleri silinir: `artwork` ve `photos` için silinmiş öğeler, `subtitles` için silinmiş dosyalar. Adı kimlik olmayan klasörlere dokunulmaz.
  - Ardından `PRAGMA optimize` çalışır.
- `appsettings.json` dosyasına `MediaManager:Backup` bölümü eklendi.
- Yeni dokümanlar: [Configuration.md](Configuration.md) (bütün ayarlar, kaynak sırası, varsayılanlar) ve [Backup-Restore.md](Backup-Restore.md) (yönetici rehberi).
- Atlanan: önbellek boyut sınırı ve "önbelleği tamamen temizle" düğmesi. Önbellek yalnızca yetim klasörler silinerek küçülür.
- Alan ölçümü sayfa açılışında yapılır; çok büyük önbellekte sayfa birkaç saniye sürebilir.
- Haftalık `wal_checkpoint(TRUNCATE)` eklenmedi; SQLite otomatik checkpoint yapıyor.
- Test sonucu: 1373 test; 1347 başarılı, 26 atlandı (FFmpeg yok); 0 uyarı.

### Phase 10 özeti

- Yönetim paneli, sunucu bilgisi ve ayarları, audit görüntüleyici ve log indirme, yedekleme, geri yükleme ve depolama tamamlandı.
- Açık kalan Roadmap kriteri: "restore sırasında bakım sayfası; restore sonrası uygulama kendini toparlar". Bakım sayfası testle doğrulandı; gerçek yeniden başlatma elle denenecek.

## Sıradaki adım

Phase 11 (Quality & Release). İB 10.5 kullanıcı kontrolü: konsolda gerçek geri yükleme (yeni pencerede yeniden başlama). Phase 9 kullanıcı kontrolü: `/admin/jobs` canlı güncelleme ve iptal (tarama sırasında). İB 9.3 kullanıcı kontrolü: bildirim zilinin canlı güncellenmesi (iki sekme veya yeni cihazdan giriş). Phase 8 kullanıcı kontrolü: galeri görüntüleyicisi tarayıcıda; FFmpeg yeniden kurulmalı (`C:\FFmpeg\bin`). Phase 7 açık kullanıcı kontrolleri: Chrome ve mobil tarayıcıda oynatma; ASS/PGS altyazılı gerçek dosya.

Phase 5 için kullanıcı testleri:
- Kriter 3: gerçek telefonla authenticator QR kurulumu ve giriş.
- Kriter 9: kök sertifika eklendikten sonra yerel ağdaki telefondan HTTPS.

## Phase 11 iş birimleri

| İB | İçerik | Durum |
|---|---|---|
| 11.1 | Performans ölçümü (hedef ölçek), arama darboğazı | ✔ Tamamlandı (ee0bb6b) |
| 11.2 | Güvenlik denetimi, dış bağlantı kontrolü, lisans listesi | ✔ Tamamlandı (9e846ec) |
| 11.3 | Erişilebilirlik denetimi | ✔ Tamamlandı (80f31ef) |
| 11.4 | Publish, install/update/uninstall.ps1, güvenlik duvarı | ✔ Tamamlandı (e5256b3) |
| 11.5 | Kullanıcı dokümantasyonu, sürüm notları | ✔ Tamamlandı |

### İB 11.1 notları

- `ScaleSeed` artık 100.000 fotoğraf da üretir (`ScaleSeedOptions.Photos`, `Target`). Ölçüm testi `ScalePerformanceTests` yalnızca `MM_SCALE_TESTS=1` ile çalışır (~3,5 dk).
- Sonuçlar ve elle ölçüm yöntemi: [Performance.md](Performance.md). Bütün veritabanı/HTTP hedefleri karşılandı (Debug derlemesi).
- Darboğaz: arama, kartları içerik türü başına ayrı sorguyla alıyordu (p95 228 ms). Şimdi tek sorgu kullanılıyor, kişi aramasında ad filtresi erişim denetiminden önce çalışıyor (p95 169 ms).
- FFmpeg ve gerçek medya gerektiren 6 metrik (Direct Play, transcode başlatma/sarma, NVENC hızı, yük altında bellek, 165.000 dosyalık yeniden tarama) elle ölçülecek; FFmpeg yeniden kurulduktan sonra kullanıcıyla yapılır.

### İB 11.2 notları

- Risks §1'in S1–S19 maddeleri tek tek doğrulandı: [Security-Audit.md](Security-Audit.md). S4 (güvenlik duvarı), S7 (dizin ACL'leri) ve S16 (`update.ps1` geri dönüşü) kurulum parçaları İB 11.4'te kapanır.
- Bulunan açık: FFmpeg/ffprobe girdileri protokol kısıtı olmadan açılıyordu. Medya klasöründeki bir oynatma listesi HTTP isteği yaptırabilirdi. Bütün girdilere `-protocol_whitelist file` eklendi (`FfmpegInput.LocalOnly`).
- Yeni testler: `OfflineDependencyTests` (kaynakta dış ağ istemcisi yok; her FFmpeg `-i` girdisi yerel), `AuthenticationTests.Passwords_and_auth_cookies_do_not_reach_the_log_files` (S14).
- Çalışma zamanı: uygulama 60 sn çalıştırıldı; yalnızca loopback dinledi, dış bağlantı yok. Tarama/oynatma/dönüştürme sırasında ağ izleme FFmpeg kurulunca elle yapılacak (komutlar Security-Audit.md'de).
- Lisans listesi `Directory.Packages.props` ile karşılaştırıldı: 13 paket ve 5 statik bileşen kayıtlı, eksik yok.

### İB 11.3 notları

- `AccessibilityAuditTests`: 36 sayfanın işaretlemesi WCAG kurallarıyla denetlenir (lang, title, tek h1, başlık sırası, atlama bağlantısı, main, img alt, form etiketi, düğme/bağlantı adı, pozitif tabindex, tekil id, aria-labelledby). Ayrıca tema belirteçlerinden 22 renk çiftinin karşıtlığı hesaplanır.
- Bulunan ve düzeltilen: oynatıcıdaki "Girişi atla" düğmesi gizliyken adsızdı; artık sunucuda varsayılan metinle çizilir.
- Atlama bağlantısı kuralı yalnızca gezinme menüsü olan sayfalara uygulanır (oynatıcı ve giriş sayfasında tekrarlanan blok yok; WCAG 2.4.1).
- Elle yapılacak kontroller (klavye akışı, 320 px, metin aralığı, NVDA, Lighthouse): [Accessibility.md](Accessibility.md).

### İB 11.4 notları

- **Eksik bulunan:** Windows hizmeti barındırma hiç bağlanmamıştı. `Microsoft.Extensions.Hosting.WindowsServices` eklendi (MIT). `ExitCodeServiceLifetime` çıkış kodunu SCM'ye iletir; aksi halde geri yükleme sonrası (kod 75) hizmet yeniden başlamazdı. Ayrıntılar ADR-0024 uygulama notlarında.
- Sürüm 1.0.0 (`Directory.Build.props`). `RuntimeIdentifiers=win-x64` ile kilit dosyaları güncellendi. Yayın kilitli restore ile yapılır.
- `deploy/` betikleri ve `publish.ps1` çalıştırıldı: `artifacts\MediaManager-1.0.0-win-x64.zip` (63 MB). Yayınlanan exe Production modunda ayrı bir veri köküyle başlatıldı; yalnızca loopback dinledi, veri klasörleri oluştu.
- `DeployScriptsTests`: betikler PowerShell 5.1 ile ayrıştırılır, UTF-8 BOM'ludur ve internet adresi içermez.
- **Elle yapılacak:** Makineyi değiştiren adımlar (hizmet, güvenlik duvarı, ACL) otomatik çalıştırılmadı. Docs/Installation.md'deki "Kurulum denetim listesi" yönetici PowerShell'de kullanıcıyla yapılacak (Phase 11 kabul 4–5 ve geri yükleme sonrası yeniden başlatma bu listede).

### İB 11.5 notları

- [User-Guide.md](User-Guide.md) (TR): bağlanma, gezinme, izleme ve kısayollar, fotoğraflar, hesap ve 2FA, roller, yönetici işleri, sık sorulanlar. Metinler koddaki arayüz etiketleriyle karşılaştırıldı.
- [Release-Notes.md](Release-Notes.md): v1.0.0 özellikleri, ölçülen performans, bilinen sınırlar, sürüm öncesi elle kontroller.
- Roadmap'teki "Deployment" belgesi ayrı yazılmadı; kurulum, güncelleme, kaldırma ve hizmet yönetimi [Installation.md](Installation.md) içindedir.
- `publish.ps1` bu belgeleri paketin `docs\` klasörüne kopyalar.

## v1.0 öncesi elle kontroller

| Kontrol | Belge |
|---|---|
| Kurulum denetim listesi (hizmet, güvenlik duvarı, ACL, yeniden başlatma, USB, geri yükleme sonrası yeniden başlama, update geri dönüşü, kaldırma) | Installation.md |
| ✔ FFmpeg kurulumu ve FFmpeg'li test çalıştırması (2026-12-06): `D:\ffmpeg` (9.0.2, kullanıcı PATH'i). 1408 test: 1405 başarılı, 0 başarısız, 3 atlandı (iki isteğe bağlı ölçek testi, TestVideo). TestVideo testi `MM_RUN_TESTVIDEO=1` ile ayrıca geçti | — |
| ◐ Elle performans metrikleri: dönüştürme başlatma 1,03 sn, sarma 1,04 sn, 2×4K 3,3×, bellek ~1,45 GB (FFmpeg dahil, `-threads 4` ile), değişmemiş yeniden tarama 10,6 sn ✔ (2026-12-06). Kalan: Direct Play (tarayıcı) | Performance.md |
| Tarama/oynatma/dönüştürme sırasında dış bağlantı izleme | Security-Audit.md |
| Erişilebilirlik elle kontrolleri ve Lighthouse | Accessibility.md |
| Tarayıcı kontrolleri: galeri görüntüleyici, bildirim zili, işler ekranı, yönetim ekranları; telefonla 2FA (Phase 5 kriter 3, 9) | — |

### Açılış logu: bağlanma adresleri (2026-12-07)

- Sorun: `dotnet run` NVENC satırında takılıyor gibi görünüyordu. Aslında sunucu çalışıyordu; FFmpeg algılaması açılıştan sonra arka planda bittiği için son satır o oluyordu.
- Eklenen: Kestrel başladıktan sonra `Adres: https://localhost:<port>` satırı (yerel ağa açıkken LAN IPv4 adresleri de). Kurulum yapılmadıysa `/setup` adresi uyarı olarak yazılır (`Hosting/AccessUrls.cs`).
- Karar: kullanıcı adı ve parola loglanmaz (CLAUDE.md §5). Varsayılan hesap yoktur; SuperAdmin `/setup` sihirbazında oluşturulur.
- Test: `AccessUrlsTests` (3 test); Web.Tests Hosting testleri geçti; 0 uyarı.

### Veri kökü seçimi (ADR-0037, 2026-12-07)

- **Karar (kullanıcı, 2026-12-07):** Veri kökü sihirbazda ve yönetim panelinde seçilir. Bu karar P0 §5'teki 2026-11-29 kararının yerine geçer.
  - Panelde veriler taşınmaz; yalnızca klasör değişir ve uygulama yeniden başlar.
  - Seçim sunucu klasör gezginiyle yapılır.
- Seçim, varsayılan kökteki `location.json` dosyasında durur. Öncelik: yapılandırma → `location.json` → varsayılan. Yapılandırmada kök verildiyse arayüzde kilitli görünür.
- Sihirbaz: ilk adım "Veri klasörleri" (ayrı form, yalnızca loopback, kurulum tamamlanmamışken).
- `/admin/storage` → "Veri klasörü": yalnızca SuperAdmin, onay kutusu zorunlu, audit `settings.data_root.changed`.
- Kurallar:
  - mutlak yol, ağ yolu değil, kütüphane klasörüyle iç içe değil;
  - klasör boş/yok ya da MediaManager verisi içeriyor (başka dosyalar varsa reddedilir);
  - yeni/boş klasör SYSTEM + Administrators + uygulama hesabıyla sınırlanır.
- Betikler: `install.ps1 -DataRoot` artık `location.json` yazar; `update.ps1` ve `uninstall.ps1` `location.json`'ı okur; `-RemoveData` dosyayı da siler.
- Kod:
  - Application: `Storage/DataRoot.cs`, `Storage/DataRootService.cs`.
  - Infrastructure: `Storage/DataRootLocationFile.cs`, `Storage/DataRootStore.cs`.
  - Web: `Components/Shared/FolderBrowser.razor`, sihirbaz ve depolama sayfası, `AppPathsResolver.SelectRoot`.
  - `BackupService` kütüphane çakışma denetimi ortak `FolderPaths.Overlap` yardımcısına taşındı.
- Testler: `DataRootServiceTests`, `DataRootStoreTests`, `DataRootPageTests`, `AppPathsResolverTests`.
- Açık (kullanıcı kontrolü): gerçek süreçte yeniden başlama (konsolda yeni pencere) ve hizmet modunda panelden kök değiştirme elle denenmedi.
