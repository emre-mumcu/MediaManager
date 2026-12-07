# MediaManager — Mimari

- **Durum:** Onaylandı (Tur 2, 2026-11-29)
- **Tarih:** 2026-11-29
- **İlgili:** [P0.md](../P0.md), [CLAUDE.md](../CLAUDE.md), [Database-Design.md](Database-Design.md), [adr/](adr/)

Bu doküman P0 §21 Tur 2'nin 5–7 ve 9–12 numaralı maddelerini karşılar. Veri modeli (madde 8) [Database-Design.md](Database-Design.md) dosyasındadır.

---

## 1. Mimari özet

Tek bir ASP.NET Core 11 süreci (process) olarak çalışan, katmanlı bir monolit.

```
 Tarayıcı (PC / telefon / tablet, yerel ağ)
     │  HTTPS :11977 (yalnızca loopback + özel ağ IP'leri)
     ▼
┌──────────────────────── MediaManager.Web ────────────────────────┐
│ Middleware: CorrelationId → RequestLog → LocalNetworkOnly →      │
│             SetupGate → Auth → RateLimit                         │
│ Blazor Web App (Static SSR + Interactive Server adaları)         │
│ Minimal API: /api/stream, /api/hls, /api/img, /api/subs, ...     │
│ CLI: reset-admin                                                 │
└────────────┬─────────────────────────────────────────────────────┘
             │ Application servisleri (use case'ler)
┌────────────▼──────────── MediaManager.Application ───────────────┐
│ Libraries · Scanning · Media · Artwork · Photos · Playback ·     │
│ Transcoding · Search · Users · Access · Jobs · Backup · Settings │
└────────────┬─────────────────────────────────────────────────────┘
             │ sözleşmeler (interface) ← Infrastructure uygular
┌────────────▼──────────── MediaManager.Infrastructure ────────────┐
│ EF Core + SQLite · Identity store · FFmpeg/FFprobe süreçleri ·   │
│ SkiaSharp · MetadataExtractor · FTS5 · Job kuyrukları · Backup   │
└────────────┬─────────────────────────────────────────────────────┘
             ▼
  SQLite (WAL)   C:\ProgramData\MediaManager\{Data,Cache,...}   Medya diskleri (salt okunur)
```

Temel ilkeler:

- **Tek süreç, tek veritabanı, dış bağımlılık yok.** Arka plan işleri, transcoding yönetimi ve web aynı süreçte çalışır. FFmpeg/FFprobe alt süreç olarak başlatılır.
- **Medya diskleri salt okunurdur.** Uygulama yalnızca kendi veri dizinine yazar.
- **Her erişim kimlik (ID) ile yapılır.** İstemci dosya yolu görmez ve göndermez.
- **Erişim kontrolü tek bir yerde tanımlıdır** ve bütün sorgular bu tanımdan geçer (§6.4).

---

## 2. ADR listesi

Kabul edilmiş kararlar: ADR-0001 … ADR-0006 (bkz. [adr/](adr/)).

Tur 2'de kabul edilenler (her biri `docs/adr/` altında ayrı dosya):

| No | Karar | Kısa gerekçe |
|---|---|---|
| 0007 | Application katmanı EF Core soyutlamalarına (`Microsoft.EntityFrameworkCore`) referans verir ve `IMediaDbContext` arayüzü tanımlar; SQLite provider yalnızca Infrastructure'dadır | Repository katmanı kurmadan (CLAUDE.md §3) sorgu yazılabilir; Domain yine bağımsız kalır |
| 0008 | Use case'ler basit Application servis sınıflarıdır (MediatR yok, handler zinciri yok) | Gereksiz soyutlama yok; DI ile test edilebilir |
| 0009 | Kimlikler **GUID v7** (`Guid.CreateVersion7()`) | Zamana göre sıralanabilir, tahmin edilemez, backup/restore'da çakışmaz |
| 0010 | Tarihler **UTC `DateTime`** olarak saklanır; `DateTimeOffset` kullanılmaz. EXIF çekim tarihi ayrı bir "yerel saat" alanıdır | SQLite'ta `DateTimeOffset` sıralanamaz ve karşılaştırılamaz; EXIF'te saat dilimi bilgisi yoktur |
| 0011 | `MediaItem` tek **TPH** hiyerarşisi: Movie, Series, Season, Episode, Video, Photo. Fotoğrafa özel EXIF alanları 1:1 `PhotoMetadata` tablosundadır | Favori, erişim, arama ve zaman çizelgesi tek tabloda çalışır; fotoğraf alanları ana tabloyu şişirmez |
| 0012 | Kullanıcı–öğe durumu tek tabloda (`UserItemData`: ilerleme, izlendi, favori, izleme listesi) | Her liste ekranında tek join; Jellyfin'in de kullandığı kanıtlanmış model |
| 0013 | 2FA anahtarları Data Protection ile şifrelenir; recovery code'lar SHA-256 hash olarak saklanır (özel `UserStore`) | CLAUDE.md §5; Identity'nin varsayılan düz metin saklamasını kapatır |
| 0014 | Sunucu tarafı oturum kaydı (`UserSession`) | "Aktif oturumlar" listesi ve tek bir oturumu sonlandırma, yalnızca cookie ile mümkün değil |
| 0015 | Erişim kontrolü merkezi bir sorgu bileşimiyle yapılır (`AccessibleItems(user)`); her endpoint testlerle doğrulanır | Yetki kontrolünü unutmak yapısal olarak zorlaşır |
| 0016 | Arka plan işleri: `System.Threading.Channels` kuyrukları ve kalıcı `BackgroundJob` tablosu (Hangfire/Quartz yok) | Yerleşik mekanizmalar yeterli; restart sonrası kurtarma tablodan yapılır |
| 0017 | SQLite yazma stratejisi: WAL, `busy_timeout=5000`, arka plan toplu yazmaları için tek bir yazma kapısı (`SemaphoreSlim(1)`) | Tek yazıcı sınırında web isteklerinin aç kalmasını önler |
| 0018 | Taşınan dosya tespiti için parmak izi: dosya boyutu + XxHash64 (ilk 1 MB + son 1 MB) | Tam dosya hash'i çok pahalı; bu yöntem pratikte yeterince benzersiz |
| 0019 | Transcoding: HLS (fMP4 segment) oturumları; FFmpeg alt süreçleri Windows **Job Object**'e bağlanır | Sunucu çökse bile yetim FFmpeg süreci kalmaz |
| 0020 | Fotoğraf işleme: **SkiaSharp** (thumbnail, yön düzeltme) + **MetadataExtractor** (EXIF) | Süreç içi ve hızlı (100.000 fotoğraf); MIT ve Apache-2.0 lisanslı |
| 0021 | Türkçe/Almanca duyarlı arama normalizasyonu (uygulama tarafında katlama + FTS5) ve özel SQLite collation (`MM_TR`) | `NOCASE` ve `unicode61` tokenizer'ı ı/İ harflerini doğru eşlemiyor |
| 0022 | Bootstrap JS ile Blazor'ın birlikte çalışma kuralları (§8.3) | Enhanced navigation ve interaktif render ile DOM çakışmasını önler |
| 0023 | Gerçek zamanlı bildirimler Blazor Interactive Server circuit'i üzerinden gönderilir; ayrı bir SignalR hub'ı ve JS SignalR istemcisi yok | Interactive Server zaten SignalR kullanıyor; ek JS kütüphanesi ve ikinci bağlantı gerekmez |
| 0024 | Dağıtım: self-contained `win-x64`, Windows Service, **program bazlı** güvenlik duvarı kuralı (yalnızca Private profil) | Port geri düşmesinde kural bozulmaz; makinedeki .NET runtime güncellemelerinden etkilenmez |
| 0025 | HTTPS sertifikası .NET `CertificateRequest` API'siyle uygulama tarafından üretilir (harici araç yok); Phase 2–4'te yalnızca localhost'ta HTTP | Harici araç kurulumu gerekmez; kimlik doğrulama olmayan fazlarda `Secure` cookie ihtiyacı yok |
| 0026 | Paket seçimi ve Central Package Management (§10) | Sürümler tek yerden yönetilir |
| 0027 | Phase 3 iskelet sayfalarında geçici sabit Türkçe metin (İB 4.6'da biter) | İskelet sayfalar zaten yeniden yazılacak |
| 0028 | "Gece Seansı" tasarım dili (§8.1) | Onaylı maket: renk, yazı tipi, kart biçimleri, kabuk |
| 0029 | Yerelleştirme: Türkçe nötr kaynak dili, özellik bazlı `.resx`, çerez tabanlı kültür seçimi (`Accept-Language` yok), `POST /culture` (§8.4) | Varsayılan dil her zaman Türkçe; dil bir kez seçilip hatırlanır |
| 0030 | Tema tercihi `mm.theme` çerezinde; koyu/açık sunucuda çizilir, sistem modu `theme-init.js` (head, eşzamanlı) ile ilk boyamadan önce çözülür; `POST /theme` | Yanıp sönme yok; JavaScript yalnızca sunucunun bilemeyeceği sistem tercihi için |
| 0031 | Dile bağımsız hata kodları (`DomainErrorCode`, `LibraryError`) ve iş mesajları (`JobMessage`, `ProgressText` = `Tür;1;2`); metin arayüzde `EnumText` kaynağından | Application/Domain katmanından arayüze Türkçe metin gitmez; şema değişmez |
| 0032 | Identity çekirdeği: `ApplicationUser` Infrastructure'da, tek `IdentityDbContext`, `TurkishLookupNormalizer` (TextFolding), `LockoutEnd` UTC DateTime (ADR-0010 istisnası), roller migration tohumu | Domain bağımsız kalır; Türkçe kullanıcı adları harf büyüklüğünden bağımsız |
| 0033 | Yerel metadata birleştirme (NFO → gömülü → dosya adı, kilitli alanlar korunur, her seferinde yeniden hesaplanır); gömülü başlık yalnızca "temiz" ise (P0 istisnası); dil ISO 639-2, ülke ISO 3166-1 kodları | Kaynak sırası iş sırasından bağımsız; bozuk sürüm adları başlığı ezmez |
| 0034 | Sunucu ayarları `ServerSetting` satırlarından yapılandırmaya eklenir (en son kaynak); tüketiciler `IOptionsMonitor` ile canlı okur | Yeniden başlatmadan geçerli olur; ayarlar yedekte; audit kaydı |
| 0035 | Yedek tek zip: `VACUUM INTO` anlık görüntüsü, ayarlar, anahtarlar, yüklemeler; yedek parolasıyla (PBKDF2 + AES-GCM) taşınabilir anahtar | Başka makinede restore (S8, T1); zamanlanmış yedek de taşınabilir anahtar üretir |
| 0036 | Geri yükleme arka planda hazırlanır (bakım modu, öncesinde yedek), dosyalar yeniden başlarken veritabanı açılmadan uygulanır; anahtarlar birleştirilir | Canlı dosya değiştirme riski yok; başka makinede taşınabilir anahtar veya onaylı 2FA sıfırlama |
| 0037 | Veri kökü sihirbazda ve yönetim panelinde (SuperAdmin) seçilir; seçim varsayılan kökteki `location.json` dosyasında durur; öncelik: yapılandırma → `location.json` → varsayılan; veriler taşınmaz, uygulama yeniden başlar | Kök arayüzden değişir ve açılışta veritabanından önce bilinir; yeni kök kısıtlı izinlerle hazırlanır |

---

## 3. Katmanların sorumlulukları (madde 6)

| Proje | Sorumluluk | Referans verdiği projeler | Paketler |
|---|---|---|---|
| **Domain** | Entity'ler, value object'ler, iş kuralları (izleme eşikleri, dosya durumu geçişleri, rol hiyerarşisi), domain exception'lar | — | Yok |
| **Application** | Use case servisleri, DTO'lar, sözleşmeler (`IMediaDbContext`, `IMediaProbe`, `IFrameExtractor`, `IImageProcessor`, `IJobQueue`, `ICurrentUser` …; zaman için .NET'in yerleşik `TimeProvider`'ı kullanılır), dosya adı ayrıştırıcı, oynatma kararı, erişim kuralları, validasyon | Domain | `Microsoft.EntityFrameworkCore` (yalnızca soyutlamalar, ADR-0007) |
| **Infrastructure** | `MediaDbContext`, EF yapılandırmaları, migration'lar, SQLite ayarları (pragma, collation), Identity store, FFmpeg/FFprobe süreç yönetimi, SkiaSharp, EXIF, FTS5 arama, job kuyrukları ve worker'lar, dosya sistemi izleme, backup, sertifika üretimi | Application, Domain | EF Core Sqlite, Identity EF, SkiaSharp, MetadataExtractor, System.IO.Hashing, QRCoder |
| **Web** | Host, `Program.cs`, DI kompozisyonu, middleware, Blazor bileşenleri, Minimal API endpoint'leri, kimlik doğrulama/yetkilendirme yapılandırması, yerelleştirme kaynakları, Sass tema katmanı, statik JS, CLI komutları, port seçimi | Application, Infrastructure (yalnızca DI kaydı için) | Serilog.AspNetCore, Serilog.Sinks.File, AspNetCore.SassCompiler, Hosting.WindowsServices |

Kurallar:

- Web, Infrastructure'daki tipleri **yalnızca** `Program.cs` ve DI genişletme metotlarında kullanır. Bileşenler ve endpoint'ler Application servislerini çağırır.
- `ApplicationUser` (Identity) Infrastructure'dadır. Domain kullanıcıyı yalnızca `UserId` (Guid) ile tanır; Application kullanıcı bilgisine `ICurrentUser` ve `IUserDirectory` üzerinden erişir.
- Dosya adı ayrıştırma, oynatma kararı ve izleme eşikleri **saf kod**dur (I/O yok). Bu yüzden yoğun birim testi bu sınıflarda yoğunlaşır.

---

## 4. Klasör ve dosya yapısı (madde 7)

```
MediaManager/
├─ MediaManager.slnx                  # .NET 11 varsayılan solution formatı
├─ global.json                        # SDK 11.0.100 sabitleme (rollForward: latestFeature)
├─ Directory.Build.props              # net11.0-windows, Nullable, TreatWarningsAsErrors, ImplicitUsings
├─ Directory.Packages.props           # Central Package Management
├─ .editorconfig
├─ CLAUDE.md · P0.md
├─ docs/                              # Status.md, Architecture.md, Database-Design.md, adr/, ...
├─ scripts/                           # install.ps1, update.ps1, uninstall.ps1, publish.ps1
├─ TestVideo/                         # kişisel test medyası (git dışı)
├─ src/
│  ├─ MediaManager.Domain/
│  │  ├─ Common/                      # DomainException, TextFolding (ADR-0021 katlaması; ad benzersizliği ve arama ortak kullanır)
│  │  ├─ Libraries/                   # MediaLibrary, LibraryFolder, LibraryKind, SourceStatus
│  │  ├─ Media/                       # MediaItem (+ Movie, Series, Season, Episode, Video, Photo),
│  │  │                               # MediaFile, MediaStream, ExternalSubtitle, Chapter, MediaSegment
│  │  ├─ Artworks/                    # Artwork, ArtworkType, ArtworkSource (namespace sınıf adıyla çakışmasın diye çoğul)
│  │  ├─ Metadata/                    # Genre, Tag, Person, MediaPerson, Collection, ContentRating
│  │  ├─ Photos/                      # PhotoMetadata
│  │  ├─ Playback/                    # UserItemData, PlaybackSession, WatchProgressPolicy
│  │  ├─ Accounts/                    # UserSession, UserDevice, UserLibraryAccess, Invitation
│  │  └─ Operations/                  # BackgroundJob, ScanIssue, AuditEntry, Notification, BackupRecord, ServerSetting
│  │                                  # ("System" adı .NET'in System namespace'ini gölgeleyeceği için kullanılmadı)
│  ├─ MediaManager.Application/
│  │  ├─ Abstractions/                # AppPaths, IMediaDbContext, ICurrentUser, IJobQueue, ... (zaman: .NET TimeProvider)
│  │  ├─ Security/                    # MediaAccess (AccessibleItems + ebeveyn filtresi), UserAccessContext
│  │  ├─ Libraries/                   # LibraryService, MediaSourceService
│  │  ├─ Scanning/                    # LibraryScanner, MediaProbeService, iş yürütücüleri, Naming/ (MovieNameParser, EpisodeNameParser, ...)
│  │  ├─ Jobs/                        # IBackgroundJobHandler, IJobProgress
│  │  ├─ Media/                       # MediaQueries, MediaHierarchy
│  │  ├─ Metadata/                    # NfoParser, NfoLocator, LocalMetadataService, EmbeddedTitles, CountryCodes (İB 6.5a), MetadataEditService (İB 6.5b)
│  │  ├─ Artwork/                     # ArtworkService, FrameSelectionPolicy
│  │  ├─ Photos/                      # PhotoQueryService, TimelineService
│  │  ├─ Playback/                    # PlaybackDecisionService, ClientProfile, ProgressService
│  │  ├─ Transcoding/                 # ITranscodeSessionManager, TranscodeProfile, EncoderKind
│  │  ├─ Search/                      # ISearchIndex, SearchService, TextNormalizer
│  │  ├─ Users/                       # UserAdminService, InvitationService, FamilyService
│  │  ├─ Jobs/                        # JobKind, JobDescriptor, IJobQueue sözleşmeleri
│  │  ├─ Backup/                      # BackupService sözleşmeleri
│  │  └─ Settings/                    # Typed ayar modelleri (PlaybackSettings, ArtworkSettings, ...)
│  ├─ MediaManager.Infrastructure/
│  │  ├─ Persistence/                 # MediaDbContext, Configurations/, Migrations/, Sqlite/ (pragma, collation interceptor)
│  │  ├─ Identity/                    # ApplicationUser, ApplicationRole, ProtectedUserStore, UserSessionStore
│  │  ├─ FileSystem/                  # LocalMediaFileSystem (IMediaFileSystem), SourceHealthMonitor, FolderWatcher, FileFingerprint
│  │  ├─ FFmpeg/                      # FfmpegOptions, FfmpegLocator, FfmpegVersion, FfmpegEnvironment (sürüm + NVENC), FfprobeClient, FrameExtractor
│  │  ├─ Processes/                   # ProcessRunner, WindowsJobObject
│  │  ├─ Health/                      # Database, FFmpeg, NVENC, DiskSpace health check'leri
│  │  ├─ Transcoding/                 # TranscodeSessionManager, HlsArgumentsBuilder, TempDirectoryJanitor
│  │  ├─ Imaging/                     # SkiaImageProcessor, ExifReader, ImageCache
│  │  ├─ Metadata/                    # (NFO dosyası IMediaFileSystem.ReadText ile okunur; ayrıştırma Application'da)
│  │  ├─ Search/                      # Fts5SearchIndex
│  │  ├─ Jobs/                        # JobQueue, JobWorker'lar (Scan, Probe, Artwork, Photo, Maintenance, Backup)
│  │  ├─ Backup/                      # SqliteBackupService
│  │  └─ Security/                    # DataProtectionSetup, CertificateGenerator
│  └─ MediaManager.Web/
│     ├─ Program.cs
│     ├─ Hosting/                     # StorageOptions, AppPathsResolver, LocalSettings, HostingSetup, NetworkOptions, PortSelector, TcpPortProbe, KestrelSetup, WindowsServiceSetup, ErrorPages
│     ├─ Logging/                     # LoggingSetup, SensitivePropertyMasker, CorrelationIdMiddleware
│     ├─ Security/                    # LocalNetworkPolicy, ServerIpv6Prefixes, LocalNetworkOnlyMiddleware, SetupGateMiddleware, ...
│     ├─ Cli/                         # ResetAdminCommand
│     ├─ Endpoints/                   # StreamEndpoints, HlsEndpoints, ImageEndpoints, SubtitleEndpoints, ProgressEndpoints, CultureEndpoints, ThemeEndpoints, PreferenceCookies
│     ├─ Localization/                # AppCultures, LocalizationSetup, DisplayFormat (ADR-0029)
│     ├─ Theming/                     # ThemePreference (ADR-0030)
│     ├─ Components/
│     │  ├─ App.razor · Routes.razor · _Imports.razor
│     │  ├─ Pages/Home/               # HomePage (hero, Devam Et ve kütüphane şeritleri)
│     │  ├─ Pages/Libraries/          # LibrariesPage (liste + ekleme formu), LibraryPage (ızgara, klasörler, işler)
│     │  ├─ Pages/Items/              # ItemPage (sahne başlık, Direct Play, teknik bilgiler), MediaBadges
│     │  ├─ Pages/Errors/             # NotFound (/not-found, /error/404), Error (/error, /error/{kod}; ErrorLayout)
│     │  ├─ Layout/                   # MainLayout (sidebar, üst çubuk, alt gezinme, offcanvas), ErrorLayout (veritabanısız), LibraryNavLinks, LanguagePicker, ThemePicker, SidebarState, NavIcons
│     │  ├─ Shared/                   # MediaTile, Shelf, CardGrid, ProgressBar, EmptyState, OfflineBadge, Toast, CardShape
│     │  ├─ Account/                  # Login, TwoFactor, Register, ForcedPasswordChange, Security, ...
│     │  ├─ Setup/                    # İlk kurulum sihirbazı
│     │  ├─ Pages/… (ileride)          # Movies/ · Shows/ · Photos/ · Player/ · Search/ · Me/
│     │  └─ Admin/                    # Users, Libraries, Sources, Jobs, Transcoding, Logs, Backup, Settings, Server
│     ├─ Resources/                   # işaret sınıfı + .resx (Türkçe nötr) + .en.resx + .de.resx, özelliklere göre (UiText, ...)
│     ├─ sasscompiler.json            # Sass derleme ayarı (yalnızca derleme zamanı)
│     ├─ Styles/                      # Sass tema katmanı (tek çıktı: wwwroot/css/app.css)
│     │  ├─ app.scss                  # giriş: tokens → Bootstrap ezmeleri → Bootstrap → theme/*
│     │  ├─ _tokens.scss              # "Gece Seansı" belirteçleri: renk, radius, font (marka tek dosyada)
│     │  ├─ _bootstrap-overrides.scss # belirteçler → Bootstrap Sass değişkenleri (dark + light)
│     │  ├─ theme/                    # tema sınıfları: _fonts, _base, _shell, _cards, _detail, _player, _gallery, _admin
│     │  └─ vendor/bootstrap-5.3.9/   # sabitlenmiş Bootstrap Sass kaynakları (değiştirilmez)
│     └─ wwwroot/
│        ├─ css/app.css               # derlenmiş, sıkıştırılmış (git'e girmez)
│        ├─ js/                       # theme-init.js (sistem teması), shell.js (menü daraltma), player-progress.js, player.js, gallery.js
│        └─ lib/                      # bootstrap-5.3.9/js, bootstrap-icons-1.13.2/, inter-4.1/, hls.js
└─ tests/
   ├─ MediaManager.Domain.Tests/
   ├─ MediaManager.Application.Tests/
   ├─ MediaManager.Infrastructure.Tests/   # gerçek SQLite, FFmpeg sentetik medya, Skia
   ├─ MediaManager.Web.Tests/              # WebApplicationFactory: endpoint yetkileri, middleware, port
   └─ MediaManager.Testing/                # yalnızca testler için yardımcılar: sentetik medya üretici, geçici SQLite, FFmpeg varlık kontrolü (K1)
```

---

## 5. Kimlik doğrulama ve 2FA mimarisi (madde 9)

### 5.1 Identity yapılandırması

- `IdentityUser<Guid>` / `IdentityRole<Guid>` (ADR-0009).
- `ApplicationUser` ek alanları: `DisplayName`, `AvatarArtworkPath`, `PreferredCulture`, `PreferredAudioLanguage`, `PreferredSubtitleLanguage`, `IsActive`, `MustChangePassword`, `ManagedByUserId` (FamilyAdmin bağı), `MaxContentRatingAge`, `HideUnratedContent`, `CanTranscode`, `MaxStreamingBitrate`, `CreatedAt`, `LastLoginAt`.
- `RequireConfirmedAccount = false` (e-posta yok). `User.RequireUniqueEmail = false`. Kullanıcı adı normalleştirmesi `TurkishLookupNormalizer` ile (ADR-0032): "İlker", "ilker" ve "ILKER" aynı hesaptır.
- **Parola politikası:** en az 10 karakter, kompozisyon kuralı yok (NIST 800-63B). Yaygın parola listesi kullanılmaz (kullanıcı kararı, 2026-11-29: ev içi kullanım için yalnızca uzunluk kuralı).
- **Kilitleme:** 5 başarısız deneme → 15 dakika. Bunun yanında giriş endpoint'inde IP başına rate limit (dakikada 10 istek).

### 5.2 Cookie ve oturum

- Cookie: `__Host-mm` · `HttpOnly` · `Secure` · `SameSite=Strict` (yerel ağda cross-site ihtiyacı yok).
- Durum değiştiren JS API çağrıları (ilerleme, favori vb.) ayrıca `X-MM-Request: 1` başlığını ister; başlık yoksa 403 döner (Risks.md S10). Blazor formları antiforgery token kullanır.
- Varsayılan oturum tarayıcı oturumu kadar sürer; "Beni hatırla" seçilirse 30 gün, kayan süreli (sliding expiration).
- **Sunucu tarafı oturum kaydı (ADR-0014):** Girişte bir `UserSession` satırı oluşturulur ve oturumun ID'si cookie'ye claim olarak eklenir. `OnValidatePrincipal` olayında bu oturum kontrol edilir (sonuç 60 saniye bellekte tutulur). Oturum iptal edildiyse veya kullanıcı pasifse cookie geçersiz sayılır. Kullanıcı "My Devices / Active Sessions" sayfasından tek bir oturumu veya tüm oturumlarını sonlandırabilir.
- Security stamp doğrulama aralığı 1 dakikadır. Parola değişimi, 2FA değişimi ve `reset-admin` stamp'i yeniler, böylece diğer oturumlar düşer.
- **Uygulama (İB 5.3a):**
  - Varsayılan yetkilendirme politikası oturum ister. Açık olanlar: giriş, kurulum ve hata sayfaları, statik dosyalar, dil/tema tercihi.
  - `/health` yalnızca `Administrator` policy'siyle (SuperAdmin, Admin) açılır (İB 5.4).
  - Oturumsuz sayfa isteği `/account/login?ReturnUrl=` adresine, API isteği 401'e gider.
  - Giriş formu gönderimi IP başına dakikada 10 ile sınırlıdır (429).
  - Hata mesajı kullanıcı adının var olup olmadığını belli etmez; bilinmeyen kullanıcıda da parola hash doğrulaması yapılır (zamanlama eşitliği).
  - Pasif hesap giriş yapamaz.
  - Çıkış antiforgery korumalı POST'tur (`/account/logout`).
  - Giriş, hatalı giriş ve çıkış denetim kaydına yazılır; parola yazılmaz.
  - Girişte kullanıcının dil tercihi bu tarayıcının dil çerezine yazılır. Böylece kültür sırası "kullanıcı → çerez → sunucu varsayılanı" olur (ADR-0029).
  - `__Host-` önekli Secure çerez, HTTPS gelene kadar (İB 5.8) `http://localhost` ve `http://127.0.0.1` üzerinde çalışır; tarayıcılar bunları güvenli bağlam sayar (Edge ile doğrulandı). Yerel ağa açılma HTTPS ile birlikte gelir. İB 5.8'den beri uygulama yalnızca HTTPS dinler.
- **Uygulama (İB 5.3b):**
  - Girişte `UserSession` ve `UserDevice` kaydı oluşturulur; oturum kimliği çerezde `mm:sid` claim'idir. Kalıcı cihaz çerezi `mm.device` (HttpOnly, Lax, 1 yıl) aynı tarayıcının girişlerini aynı cihaza bağlar; başka kullanıcının cihaz kimliği devralınmaz.
  - Her istekte önce security stamp, sonra oturum doğrulanır (60 sn önbellek). Aynı süreçteki iptal önbelleği hemen temizler.
  - Security stamp yeniden doğrulaması principal'ı yeniden üretirken `mm:sid` claim'ini düşürüyordu; `OnRefreshingPrincipal` ile korunur, aksi halde kullanıcı her dakika oturumdan düşerdi (testle doğrulandı).
  - `/account/sessions`: kullanıcı başka bir oturumunu veya geçerli oturum dışındakilerin hepsini kapatır. `/account/password`: parola değişince diğer oturumlar kapanır, bu oturumun çerezi yeniden verilir.
  - `MustChangePassword`: claim'i olan kullanıcının sayfa istekleri `/account/password`'e yönlenir, API istekleri 403 alır.
  - Yeni cihaz bildirimi İB 5.6'da (bildirim tablosu ile).

### 5.3 TOTP 2FA

- Identity'nin yerleşik authenticator token provider'ı kullanılır (RFC 6238, 30 saniye, 6 hane).
- **Saklama (ADR-0013):** `ProtectedUserStore`, `UserStore`'dan türetilir.
  - Authenticator key, `IDataProtector("MediaManager.Identity.AuthenticatorKey.v1")` ile şifrelenerek yazılır ve okunurken çözülür.
  - Recovery code'lar `IUserTwoFactorRecoveryCodeStore` metotları ezilerek (`ReplaceCodesAsync`, `RedeemCodeAsync`, `CountCodesAsync`) **SHA-256 hash** olarak saklanır. Kodlar yüksek entropili olduğu için tuzsuz SHA-256 yeterlidir. Kullanıcıya yalnızca üretildiği anda bir kez gösterilir.
- QR kod: **QRCoder** ile sunucuda SVG olarak üretilir. `otpauth://` URI'sindeki issuer değeri yapılandırmadaki ürün adından gelir.
- Etkinleştirme akışı: anahtar üretilir → QR ve manuel anahtar gösterilir → kullanıcı kodu doğrular → 2FA etkinleşir → 10 recovery code gösterilir.
- **Uygulama (İB 5.6):**
  - Giriş iki adımlıdır. Parola doğruysa ve tarayıcı güvenilir cihaz değilse bekleyen giriş 5 dakikalık `__Host-mm.2fa` çerezine yazılır; oturum ve kimlik çerezi ancak `/account/login/2fa` adımından sonra verilir.
  - Güvenilir cihaz çerezi `__Host-mm.trusted` adını taşır, 30 gün geçerlidir ve security stamp'e bağlıdır.
  - "Güvenilir cihazları unut" bu tarayıcının çerezini hemen siler; diğer tarayıcılar security stamp denetimiyle en geç 1 dakikada düşer.
  - 2FA'yı etkinleştirme, kapatma ve cihazları unutma diğer oturumları kapatır.
  - Admin 2FA sıfırlaması (`UserManagementService.ResetTwoFactorAsync`) anahtar ve kodları siler, kullanıcının bütün oturumlarını kapatır.
  - Kod tekrar kullanımı (aynı 30 sn penceresinde) engellenmez (Identity varsayılanı); kilitleme ve hız sınırı deneme saldırısını sınırlar.
- **Güvenilir cihaz:** Identity'nin `TwoFactorRememberMe` cookie'si (30 gün). "Güvenilir cihazları unut" işlemi security stamp'i yeniler.
- **Yeni cihaz bildirimi:** Girişte cihaz parmak izi (user-agent ailesi + kalıcı cihaz cookie'si) `UserDevice` tablosunda yoksa uygulama içi bildirim oluşturulur. Kullanıcının ilk girişi bildirilmez. Bildirim zili İB 9.3'te gelir; o zamana kadar kayıtlar yazılır ve "Oturumlarım" sayfasında son 30 günde ilk kez görülen cihazlar "Yeni cihaz" rozeti taşır (kullanıcı kararı, 2026-11-30).
- Admin/SuperAdmin için 2FA zorunluluğu bir ayardır; **varsayılan kapalı** (kullanıcı kararı, 2026-11-29). Zorunluysa 2FA'sı olmayan admin girişten sonra 2FA kurulum sayfasına yönlendirilir. Ayar (`Security.RequireAdminTwoFactor`) Phase 10'a kadar kullanıcılar sayfasında, yalnızca SuperAdmin'e görünür (kullanıcı kararı, 2026-11-30).

### 5.4 Hassas işlemlerde yeniden kimlik doğrulama

Parola değişimi, 2FA değişimi, kullanıcı silme ve restore işlemleri bir policy ile korunur: oturumdaki `auth_time` son 10 dakika içinde değilse kullanıcı parolasını (ve 2FA kodunu) yeniden girer.

**Uygulama (İB 5.6):**
- Kimlik çerezi `mm:auth_time` claim'ini (Unix saniye) taşır. Girişte yazılır, yeniden kimlik doğrulamada yenilenir, security stamp yenilemesinde korunur.
- Kural `RecentAuthentication`'dadır (10 dk, 1 dk saat payı). Parola, 2FA ayarları ve kullanıcı silme sayfaları ve işlemleri `OnInitialized`'da denetler ve `/account/reauth?ReturnUrl=...` sayfasına yönlendirir. Böylece görüntüleme ve form gönderimi birlikte korunur.
- Policy yerine sayfa kapısı seçildi: Static SSR'de yetkisiz policy 403 döndürür, oysa burada kullanıcıyı doğrulama sayfasına götürüp geri döndürmek gerekir.
- Hatalı parola ve kod kilitlemeye sayılır. Giriş, 2FA, yeniden kimlik doğrulama ve kayıt formları aynı hız sınırındadır.

### 5.5 Roller ve yetkilendirme

Policy'ler: `RequireAdmin` (SuperAdmin, Admin) · `RequireSuperAdmin` · `ManageUsers` · `ManageFamily` · `ManageLibraries` · `ManageServer`.

Resource-based handler'lar:

- `LibraryAccessHandler`: kullanıcının kütüphaneye erişimi var mı?
- `ItemAccessHandler`: kütüphane erişimi ve ebeveyn filtresi.
- `ManagedUserHandler`: FamilyAdmin bu kullanıcıyı yönetebilir mi?

**FamilyAdmin yetki önerisi (Karar noktası K2):**

| İşlem | SuperAdmin | Admin | FamilyAdmin | User | Child |
|---|:-:|:-:|:-:|:-:|:-:|
| Sunucu ayarları, backup/restore, loglar | ✔ | ✔ (restore hariç) | — | — | — |
| Kütüphane ve medya kaynağı yönetimi | ✔ | ✔ | — | — | — |
| Metadata ve kapak düzenleme | ✔ | ✔ | ✔ (erişebildiği kütüphanelerde) | — | — |
| Kullanıcı oluşturma ve davet | ✔ | ✔ (Admin ve altı) | ✔ (yalnızca User/Child, kendine bağlı) | — | — |
| Parola/2FA sıfırlama | ✔ | ✔ (SuperAdmin hariç) | ✔ (yalnızca kendine bağlı) | — | — |
| Kütüphane erişimi atama | ✔ | ✔ | ✔ (yalnızca kendi erişebildiği kütüphaneleri, kendine bağlı kullanıcılara) | — | — |
| Ebeveyn kontrolü ayarları | ✔ | ✔ | ✔ (kendine bağlı) | — | — |
| İzleme geçmişini görme | ✔ | ✔ | ✔ (yalnızca kendine bağlı **Child**) | Kendi | Kendi |
| Transcoding izni ve bitrate sınırı | ✔ | ✔ | — | — | — |

Uygulama (İB 6.5b): "Metadata düzenleme" satırı `UserAccessContext.CanEditMetadata` ile uygulanır. Düzenlenen öğe her zaman erişim filtresinden geçer (ADR-0015); FamilyAdmin yalnızca erişebildiği kütüphanelerin öğelerini düzenler. Kapak düzenleme İB 6.6'da gelir.

### 5.6 İlk kurulum ve davet

- `SetupGateMiddleware` (İB 5.2):
  - Kurulum tamamlanmadıysa her sayfa isteği `/setup` sayfasına yönlendirilir; API istekleri 503 alır. Statik dosyalar, hata sayfaları ve dil/tema tercihleri açıktır.
  - `/setup` yalnızca loopback adresinden açılır ve gönderilir; başka bir bilgisayardan 403 ve açıklama gösterilir.
  - Kurulum tamamlanınca `Setup.CompletedAt` ayarı `ServerSetting` tablosuna yazılır ve `/setup` kalıcı olarak 404 döner. Durum süreç içinde önbelleklenir (`SetupState`).
  - Kullanıcı varsa (ör. geri yüklenmiş veritabanı) kurulum yeniden yapılamaz.
- Sihirbaz şunları sorar ve kaydeder:
  - SuperAdmin hesabı.
  - Sunucunun varsayılan dili (`Localization.DefaultCulture`); dil seçmemiş kullanıcılar için kültür sağlayıcısı olarak kullanılır.
  - FFmpeg klasörü: denetlenir, `appsettings.Local.json` dosyasına yazılır ve `FfmpegEnvironment.Reconfigure` ile yeniden başlatmadan uygulanır.
  - Veri kökü ilk adımda, ayrı bir formla seçilir (ADR-0037): varsayılan, sunucu klasör gezginiyle seçilen veya daha önce kullanılan klasör. Seçim `location.json` dosyasına yazılır ve uygulama yeniden başlar. Yapılandırmada verilen kök yalnızca gösterilir. Parola alanları hata sonrası sayfaya geri yazılmaz.
- **Davet kodu:** 12 karakterlik base32 rastgele değer; veritabanında SHA-256 hash olarak saklanır. Varsayılan süre 7 gün, tek kullanımlık. Rol, kütüphane erişimleri ve (FamilyAdmin oluşturduysa) `ManagedByUserId` önceden atanır.
- **Uygulama (İB 5.5):**
  - `Users/UserManagementPolicy` yetki tablosunu (K2) saf kurallar olarak tutar. `UserManagementService` ve `InvitationService` buna göre çalışır. Sayfalar `ManageUsers` policy'si (SuperAdmin, Admin, FamilyAdmin) ile korunur; kapsam servis katmanında daraltılır ve yönetilemeyen hesap 404 döner.
  - Kimse kendi hesabını yönetim ekranından değiştiremez. Bu yüzden en az bir etkin SuperAdmin her zaman kalır; ayrıca "son SuperAdmin" denetimi gerekmez. Silme gelince (İB 5.6) bu kural yeniden ele alınır.
  - Kullanıcı oluşturma ve parola sıfırlamada 16 karakterlik geçici parola (karıştırılabilen karakterler yok) üretilir ve yalnızca o yanıtta gösterilir; `MustChangePassword` açılır.
  - Pasifleştirme ve parola sıfırlama kullanıcının bütün sunucu tarafı oturumlarını hemen kapatır. Rol değişimi ve pasifleştirme security stamp'i yeniler; erişim bağlamı önbelleği (`MediaAccess`) hemen silinir.
  - FamilyAdmin yalnızca kendi erişebildiği kütüphaneleri atar. Başka bir yöneticinin verdiği erişimlere dokunamaz.
  - Davet, ebeveyn kontrolü ayarlarını da taşır. Kod gösterilirken `ABCD-EFGH-JKLM` biçimindedir; karşılaştırmada tire, boşluk ve harf büyüklüğü yok sayılır (kültürden bağımsız).
  - Geçersiz, kullanılmış ve süresi dolmuş kodlar aynı mesajı alır. `/account/register` gönderimi giriş formuyla aynı hız sınırındadır (IP başına dakikada 10).
  - Kayıt başarısız olursa (ör. kullanıcı adı alınmış) kod kullanılmış sayılmaz.

### 5.7 `reset-admin` (CLI)

- `Program.cs` ilk argüman `reset-admin` ise web host'u başlatmaz. Yalnızca yapılandırma, `MediaDbContext` ve Identity içeren minimal bir host kurar, komutu çalıştırır ve çıkış kodu döndürür.
- Ön koşul: Windows yönetici yetkisi (`WindowsPrincipal.IsInRole(Administrator)`). Değilse çıkış kodu 2 ile ve açıklayıcı bir mesajla sonlanır.
- Yaptıkları: 16 karakterlik geçici parola, `MustChangePassword = true`, 2FA kapatılır (authenticator key ve recovery code'lar silinir), kilit kaldırılır, security stamp yenilenir, tüm `UserSession` kayıtları iptal edilir, audit kaydı yazılır.
- Servis çalışırken de güvenle kullanılabilir (WAL + `busy_timeout`).
- **Uygulama (İB 5.7):**
  - `Program.cs` ilk argümanı denetler; `Hosting/AdminRecoveryCommand` `Host.CreateApplicationBuilder` ile minimal host kurar.
  - Bu host yalnızca `AddMediaManagerAccountStore` içerir (veritabanı, Data Protection, Identity); arka plan servisi, FFmpeg veya iş kuyruğu yoktur. Veri dizini web uygulamasıyla aynı çözümlenir (`AddMediaManagerPaths`).
  - Veritabanı yoksa veya bekleyen migration varsa hiçbir şeyi değiştirmez (çıkış kodu 1); migration'ı sunucu uygular.
  - İş `Application/Accounts/AdminRecoveryService`'tedir. Denetim kaydı `cli.reset_admin`, `AuditActor.Cli`.
  - Çıkış kodları: 0 başarılı, 1 hata, 2 yönetici yetkisi yok. Konsol metinleri `CliText` kaynağından (tr/en/de) gelir; çıktı UTF-8'dir.
  - Kullanım: `docs/Installation.md`.

### 5.8 Data Protection

- Anahtarlar: `Data\keys\`. `ProtectKeysWithDpapi(protectToLocalMachine: true)` ve dizin ACL'i yalnızca SYSTEM, Administrators ve servis hesabına açık.
- Makine kapsamının seçilme nedeni: servis hesabı değişse bile anahtarlar çözülebilir. Güvenlik sınırını ACL sağlar.

---

## 6. Medya tarama, görsel üretimi, fotoğraf ve transcoding mimarisi (madde 10)

### 6.1 Arka plan iş altyapısı (ADR-0016)

```
 Tetikleyiciler                      JobQueue (Channels, öncelikli)         Worker'lar (paralellik)
 ─────────────                       ─────────────────────────────          ───────────────────────
 Manuel / zamanlanmış tarama ─┐      High:   Scan, PlaybackPrep             ScanWorker      (1 / kütüphane)
 FolderWatcher (debounce 30s) ├────► Normal: Probe, PhotoExif               ProbeWorker     (varsayılan 4)
 SourceHealthMonitor (60s)  ──┤      Low:    Artwork, PhotoThumb,           ArtworkWorker   (varsayılan 2)
 Admin işlemleri            ──┘              Maintenance, Backup            PhotoWorker     (varsayılan 4)
                                                                            MaintenanceWorker (1)
        ▲                                     │
        └──── BackgroundJob tablosu ◄─────────┘  (durum, ilerleme, hata, deneme sayısı)
```

- Her iş, `BackgroundJob` tablosunda bir satırdır: `Queued → Running → Succeeded | Failed | Cancelled | Interrupted`.
- **Birleştirme (İB 6.3b):**
  - Aynı tür ve hedef için kuyrukta bekleyen (`Queued`) iş varsa yeni istek ona katılır.
  - Çalışan (`Running`) işe katılmaz: çalışma sırasında gelen istek (ör. tarama sürerken klasörde değişiklik) bir sonraki işi kuyruğa alır, böylece değişiklik kaçmaz.
  - Aynı kütüphanenin iki taraması aynı anda çalışmaz: bugün tek işçi var; paralel işçilere geçildiğinde ScanWorker kütüphane başına 1 olur.
- **Restart kurtarma:** Başlangıçta `Running` durumundaki işler `Interrupted` olarak işaretlenir. İşler idempotent tasarlandığı için yeniden kuyruğa alınır.
- **İptal:** Her işe ait bir `CancellationTokenSource`; FFmpeg alt süreçleri iptalde sonlandırılır.
- **Tekrar deneme:** En fazla 3 deneme, üstel bekleme süresi.
- Düşük öncelikli işler, aktif transcoding varken paralellik sınırını yarıya indirir.
- **İlerleme:** İşçi, işin başlamasını, kaydedilen ilerlemeyi (en sık 2 saniyede bir) ve bitişini `JobChangeNotifier` sinyaliyle bildirir. Kuyruğa alma, iptal ve yeniden deneme de sinyal üretir. `/admin/jobs` (Interactive Server) bu sinyale abone olur ve listeyi en sık 1 saniyede bir yeniler (ADR-0023; İB 9.5).
- **İptal ve yeniden deneme (İB 9.5):** `IJobControl` (Infrastructure: `JobControl`). Bekleyen iş hemen iptal olur. Çalışan iş için `RunningJobs` kaydındaki iş belirteci tetiklenir; FFmpeg/FFprobe süreci `ProcessRunner` tarafından süreç ağacıyla sonlandırılır ve iş `Cancelled` olur. Başarısız veya iptal edilmiş iş `Requeue` ile deneme sayacı sıfırlanarak yeniden kuyruğa alınır.

### 6.2 Medya kaynakları ve çevrimdışı durum

- `SourceHealthMonitor` her 60 saniyede bir her `LibraryFolder` için `Directory.Exists` kontrolü yapar. Kontrol 5 saniyelik zaman aşımıyla ayrı bir görevde çalışır, çünkü UNC yollarında bu çağrı uzun süre takılabilir.
- Durumlar: `Online`, `Offline`, `AccessDenied`. Geçişler loglanır ve admin'e bildirim gönderilir.
- `Offline → Online` geçişinde o klasör için artımlı tarama kuyruğa alınır.
- **Çevrimdışı klasörün öğeleri silinmez.** Sorgular `IsAvailable` bilgisini klasör durumundan türetir. Oynatma endpoint'i çevrimdışı içerik için 409 ve açıklayıcı bir mesaj döner.
- **Uygulama (İB 6.1):**
  - `Libraries/SourceHealthService`: her klasörü 5 sn zaman aşımıyla yoklar (`IMediaFileSystem.ProbeFolder`: yok veya bağlı değil → Offline, okunamıyor → AccessDenied). Geçişleri loglar; etkin SuperAdmin ve Admin'lere bildirim kaydı yazar (zil İB 9.3). Çevrimdışı veya erişimsiz bir klasör yeniden bağlanınca kütüphanenin taraması kuyruğa alınır; tarayıcı değişmeyen dosyalara dokunmadığı için tarama artımlıdır. İlk bilinen durum (Unknown'dan geçiş) bildirilmez.
  - `FileSystem/SourceHealthMonitor` (Infrastructure, `BackgroundService`): açılışta ve her 60 sn'de bir çalışır. `MediaManager:Sources:MonitorEnabled` ile kapatılabilir; bellekte çalışan test sunucusu kapatır.
  - Kütüphane eklerken ve klasör eklerken de aynı yoklama kullanılır (erişimsiz klasör AccessDenied olarak kaydedilir). Eşlenmiş ağ sürücüleri (`Z:\`) reddedilir ve UNC yolu önerilir (P0 §6).
  - Klasör çıkarma ve kütüphane silme (yöneticiler; onay kutusu ve yeniden kimlik doğrulama): veritabanı kayıtları silinir, diskteki dosyalara dokunulmaz. Klasör çıkarıldığında başka klasörde dosyası kalmayan öğeler ve izleme verileri aynı işlemde silinir. Üretilmiş görsellerin önbellek dosyaları bakım işiyle temizlenecek (İB 10.x).
- **`FolderWatcher` (İB 6.3b):**
  - Nerede çalışır: yalnızca **sabit disklerdeki** (`DriveType.Fixed`) çevrimiçi klasörlerde ve "değişiklikleri izle" ayarı açık kütüphanelerde.
  - Ne yapar: son olaydan sonra 30 sn sessiz kalınınca (`MediaManager:Scanning:WatcherDebounceSeconds`) **kütüphanenin taramasını** kuyruğa alır.
    - Kullanıcı kararı (2026-11-30): alt dizin taraması yapılmaz. Taşınma ve kayıp tespiti kütüphane genelinde çalışır; tarayıcı değişmeyen dosyaları okumadığı için maliyet yalnızca klasör listelemesidir.
  - İzlenmeyenler: UNC klasörleri (olay kaçırır, P0 §6) ve çıkarılabilir diskler (açık izleme tanıtıcısı "güvenli kaldır"ı engeller). Bunlar zamanlanmış tarama ve yeniden bağlanma taramasıyla güncellenir.
  - İzlenen klasör listesi 60 sn'de bir veritabanıyla eşitlenir. Tampon taşarsa kütüphane taranır ve izleyici yeniden kurulur.
- **Zamanlanmış tarama (İB 6.3b):** `ScanScheduler` dakikada bir çalışır. Şu koşullarda kütüphanenin taraması kuyruğa alınır:
  - `ScanIntervalMinutes` aralığı (varsayılan 360, 0 = kapalı, 15 dk–1 hafta) son taramadan veya son tarama işinden beri dolmuştur. Son iş başarısız olsa bile sayılır; böylece başarısız tarama her dakika yeniden denenmez.
  - En az bir klasörü çevrimiçidir.
- **Günlük bakım (İB 6.3b):** `Maintenance` işi 30 günden uzun süredir kayıp olan dosyaları siler (`MediaManager:Scanning:MissingRetentionDays`). Dosyası kalmayan öğe, izleme verisi ve ekstralarıyla birlikte gider.
- **Arayüz (İB 6.3b):** Tarama aralığı ve izleme kütüphane ayarlarından değiştirilir; tarama sorunları kütüphane sayfasında yöneticilere listelenir.

### 6.3 Tarama hattı

```
ScanWorker(library)
 1. Enumerate   : EnumerationOptions { RecurseSubdirectories, IgnoreInaccessible, AttributesToSkip = Hidden|System }
                  yalnızca çevrimiçi klasörler; uzun yol ve Unicode desteği .NET'te yerleşik
 2. Diff        : (LibraryFolderId, RelativePath) → DB'deki MediaFile; boyut + mtime karşılaştırması
                  → Yeni | Değişmiş | Değişmemiş | Kayıp
 3. Move detect : Kayıp ↔ Yeni eşleştirme, parmak izi ile (ADR-0018) → MediaFile yeniden bağlanır, MediaItem ID'si korunur
 4. Parse       : Naming/ ayrıştırıcıları (saf kod) → Movie/Series/Season/Episode/Video/Photo + sürüm/parça/ekstra
 5. Local meta  : LocalMetadataService: NFO → gömülü etiket (temiz başlık) → dosya adı; kilitli alanlara dokunmaz (ADR-0033)
 6. Persist     : 500'lük gruplar halinde, yazma kapısı altında kısa transaction'lar
 7. Enqueue     : Yeni/değişmiş dosyalar için Probe; ardından Artwork veya PhotoExif + PhotoThumb
 8. Missing     : Kayıp dosyalar MediaFile.State = Missing (silinmez); 30 gün sonra bakım işi temizler
 9. Report      : ScanIssue kayıtları (erişilemeyen yol, bozuk dosya, tanınmayan ad)
```

- **Tanınmayan dosyalar:** Movies veya TV Shows kütüphanesinde ayrıştırılamayan video, `Video` türünde "eşleşmemiş" olarak kaydedilir ve Unmatched Media sayfasında listelenir.
  - Uygulama (İB 6.7): `/libraries/unmatched` (yalnızca SuperAdmin/Admin), `UnmatchedMediaService`. Çevrimiçi eşleştirme yok: yönetici öğeyi düzenler ve "Eşleşti" ile listeden çıkarır (öğe genel video kalır) ya da dosyayı yeniden adlandırıp taratır.
- **Yaş sınırı düzenleme (İB 6.7):** öğe yaş sınırı düzenleme sayfasında ve toplu düzenlemede (koda göre ayarla / kaldır), yetki metadata düzenlemeyle aynı (K2); değişince `ContentRating` kilitlenir. Kütüphane varsayılanı kütüphane ayarlarında, yalnızca yöneticiler.
- **Uygulama (İB 6.3a):** `LibraryScanner` kütüphane genelinde çalışır: klasör yoklaması (çevrimdışı klasöre dokunulmaz, erişim yoksa sorun kaydı) → fark (yeni, değişmiş, geri gelen, kaybolan) → parmak iziyle taşınma → yeni dosyalar (aynı ad+yıl tek `Movie`, dosyada `VersionLabel`/`PartNumber`; ekstralar filmlerden sonra sahibine `ParentId` ile bağlanır) → harici altyazılar (`ExternalSubtitle`) → taranan klasörlerin `ScanIssue` kayıtlarının yenilenmesi. Kurallar: docs/Media-Naming.md. NFO (adım 5) İB 6.5; TV taraması İB 6.4a'da eklendi (aşağıda); `FolderWatcher` ve zamanlanmış tarama İB 6.3b.
- **Ekstralar ve erişim:** Ekstralar listelerde gösterilmez. Ebeveyn kontrolünde yaş sınırı sırası: öğe → üst öğe (ParentId) → dizi (SeriesId) → kütüphane varsayılanı.
- **Diziler (İB 6.4a):**
  - TV Shows taraması: bölümler dizi (ad + yıl) → sezon (numara; yayın tarihli bölümlerde yayın yılı) → bölüm (numara veya yayın tarihi) hiyerarşisine bağlanır. Sezon ve bölüm `SeriesId` taşır; dizi ekstraları diziye bağlanır.
  - Bölüm silen işlemler (kayıp dosya temizliği, klasör çıkarma) ardından `MediaHierarchy.RemoveEmptyContainersAsync` ile boş kalan sezonları ve bölümü kalmayan dizileri siler.
  - Sayfalar:
    - Dizi sayfası `/series/{id}?season=N`: sezon seçici ve bölüm listesi, kullanıcının izleme durumu ve ilerlemesiyle. P0'daki "Seasons" sayfası budur.
    - Bölüm, içerik sayfasında "Dizi › Sezon" yoluyla gösterilir. `/items/{diziId}` ve `/items/{sezonId}` dizi sayfasına yönlenir.
  - Kapaklar: kendi posteri olmayan dizi kartı ve sayfası, ilk bölümün görsellerini kullanır (sorgu anında). Gerçek dizi ve sezon kapakları İB 6.6'da gelir.
- **Gezinme (İB 6.5c):** `/people/{id}` (görevlere göre içerikler; bölümdeki görev dizi olarak), `/collections` ve `/collections/{id}`, kütüphane sayfasında tür/etiket filtresi (`?genre=`, `?tag=`; adlar `TextFolding` ile eşleşir). Bütün sorgular erişim filtresinden geçer; görülebilen içeriği olmayan kişi veya koleksiyon 404 döner (adı sızmaz).
- **Sıradaki bölüm (İB 6.4b, `PlaybackProgressService`):**
  - Ana sayfadaki "Sıradaki" şeridi, kullanıcının izlemeye başladığı (en son etkinlik önce, en fazla 20) her dizide izlenmemiş ilk bölümü gösterir: sezon ve bölüm sırası, özel bölümler hariç. Yarıda kalan bölüm "Devam Et"te olduğu için burada gösterilmez; bütün bölümleri izlenmiş dizi listelenmez.
  - Dizi sayfasındaki düğme: yarıda kalan bölüm ("Devam et"), yoksa izlenmemiş ilk bölüm ("Sıradaki bölüm"; hiç izlenmemişse "İzlemeye başla").
  - "Devam Et" kartları bölümlerde dizi adını ve `S01 · B02` kodunu gösterir. TV kütüphanesi "son eklenenler" şeridi diziyi en son eklenen bölümüne göre sıralar.
  - Erişim filtresi (ADR-0015) bütün sorgulara uygulanır.
  - Şerit, dizi başına bir sorgu yapar (en fazla 20). Ölçek testi İB 6.8'de.
- **FFprobe:** `ffprobe -v error -print_format json -show_format -show_streams -show_chapters`. Sonuç `MediaFile` ve `MediaStream`'e yazılır. Boyut ve mtime değişmedikçe yeniden çalıştırılmaz.

### 6.4 Erişim kontrolü (ADR-0015)

Application katmanında tek bir giriş noktası vardır:

```csharp
IQueryable<MediaItem> AccessibleItems(UserAccessContext user)
// = items.Where(i => user.LibraryIds.Contains(i.LibraryId))
//        .Where(ParentalFilter(user.MaxRatingAge, user.HideUnrated))
```

Uygulama (İB 5.4): `Security/MediaAccess` — `ItemsAsync` (AccessibleItems), `LibrariesAsync`, `GetContextAsync`.

- SuperAdmin ve Admin bütün kütüphaneleri görür ve yönetir: oluşturma, klasör ekleme, tarama, iş geçmişi ve klasör yolları. Ebeveyn filtresi onlara uygulanmaz.
- Diğer roller yalnızca `UserLibraryAccess` ile verilen kütüphaneleri görür. Klasör yolları ve iş geçmişi onlara gönderilmez.
- Ebeveyn filtresi: öğenin `ContentRatingId`'si yoksa kütüphanenin `DefaultContentRatingId`'si kullanılır. İkisi de yoksa öğe derecelendirilmemiş sayılır ve `HideUnratedContent` açıksa gizlenir.
- Erişilemeyen öğe, dosya veya görsel 404 döner; varlığı sızdırılmaz.

- Bütün listeleme, arama, detay, görsel, altyazı, streaming ve HLS sorguları buradan başlar.
- `UserAccessContext` (kütüphane ID'leri ve ebeveyn ayarları) istek başına bir kez yüklenir ve 60 saniye bellekte tutulur.
- **Testlerle zorlanır** (`AccessControlTests`; endpoint listesi `EndpointDataSource`'tan okunur):
  - Anonim rotalar sabit bir listeyle karşılaştırılır.
  - Korumalı her rota oturumsuz çağrılınca reddedilir.
  - Kimlik alan her rota "erişimi olmayan kullanıcı" ve "Child + yaş sınırı" senaryolarıyla çağrılır.
  - Yeni bir açık veya kimlikli rota bu listelere eklenmezse test başarısız olur.
- **Dosya yolu güvenliği:** `LibraryFolder.ResolveFullPath(relativePath)` (Domain; Architecture'daki "SafePathResolver") önce göreli yolu doğrular (mutlak yol, sürücü harfi, `..`, `.` reddedilir), sonra `Path.GetFullPath(Path.Join(folder.Path, relativePath))` sonucunun klasör kökünün altında olduğunu kontrol eder. Yalnızca veritabanından gelen yollar kullanılır. Ek olarak dosya listeleme junction/symlink'leri izlemez (`LocalMediaFileSystem`).

### 6.5 Kapak ve backdrop üretimi (video)

`ArtworkWorker`, `FrameSelectionPolicy` (saf kod) ve `FrameExtractor` (FFmpeg):

```
Kaynak önceliği: Kullanıcı > Klasördeki yerel görsel > Gömülü kapak (attached_pic) > Video karesi

Video karesi:
 t0 = süre ≥ 120 sn ? 60 sn (ayar) : süre × %10
 Aday noktalar: t0, t0+15, t0+30, t0+60, süre × %25, süre × %50
 Her aday için: ffmpeg -ss t -i <dosya> -map 0:<video akışı> -vf "thumbnail=50,scale='min(1920,iw)':-2" -frames:v 1 → {Cache}\tmp\*.png
   → 50 karelik pencereden en temsilci kare seçilir (gömülü kapak akışı değil, asıl video akışı)
   → SkiaSharp ile örneklenmiş luma: ortalama < 20 (siyah) veya standart sapma < 6 (tek renk) ise aday reddedilir
 İlk geçerli aday kullanılır; hiçbiri geçerli değilse t0'daki kare kullanılır.

Çıktılar (Cache\artwork\{id[0..2]}\{id}\):
 backdrop.webp   1920 px genişlik (16:9)
 poster.webp     2:3 dikey, karenin merkezinden kırpma, 600 px genişlik
 thumb.webp      400 px genişlik (bölüm kartları, ızgaralar)
 Boyutlandırma ve kırpma SkiaSharp ile yapılır; FFmpeg yalnızca kareyi çıkarır.
```

- HDR videolarda kare çıkarılırken `zscale` + `tonemap` filtresi kullanılır (yalnızca tek kare için, hafif). Bu, oynatmadaki tone mapping'ten (v1 kapsamı dışı) farklıdır.
- **Elle kare seçimi:** Detay sayfasında bir zaman kaydırıcısı bulunur. Seçilen zamanda önizleme karesi istenir (önizleme cache'lenmez), kullanıcı onaylarsa `Artwork.Source = User`, `FrameTime = t` olur.
- **Dizi ve sezon:** Klasörde yerel görsel varsa o kullanılır; yoksa ilk bölümün karesi.
- **ETag:** `Artwork.Version` değeri. `Cache-Control: private, max-age=31536000, immutable` ve URL'ye `?v={Version}` eklenir.
- **Uygulama (İB 6.6a):** `ArtworkService.RefreshAsync` her tarama zincirinin sonunda (ArtworkBatch) çalışır.
  - Tür başına kaynak: kullanıcı (dokunulmaz) → yerel görsel (videoya özel ad genel addan önce; thumb yoksa backdrop görseli) → gömülü kapak (yalnızca poster) → kare.
  - Yerel görsel yolu ve değişiklik zamanı `Artwork` üzerinde tutulur. Dosya değişince yeniden üretilir; silinince kareye dönülür.
  - Yerel görsel en fazla 20 MB ve 50 MP; okunamazsa kareye dönülür.
  - Dizi kapağı dizi klasöründen, sezon kapağı `seasonNN-poster.jpg` veya sezon klasöründen, yoksa ilk bölümün karesinden. 6.4a'daki ilk bölüm görseli geçici çözümü kaldırıldı.
  - HDR tone mapping: `zscale=tin=…:min=bt2020nc:pin=bt2020:rin=tv:t=linear:npl=100:p=bt709` (doğrusallaştırma ve birincil dönüşüm tek adımda; ayrı adımda FFmpeg "no path between colorspaces" verir) → `tonemap=hable` → BT.709. HLG'de giriş `arib-std-b67`. Süzgeç çalışmazsa düz kare alınır.
- **Uygulama (İB 6.6b):** `ArtworkEditService` + `/items/{id}/artwork` sayfası (yetki: metadata düzenleme ile aynı, K2).
  - Kare seçimi: kaydırıcı ve `/api/img/{id}/preview?t=` (WebP, `no-store`, yalnızca düzenleyici). Onaylanan kare üç türü `Source = User` ile yeniden üretir. Dizi/sezonda ilk bölümün videosu kullanılır.
  - Yükleme (S12): en fazla 20 MB / 50 MP; WebP olarak yeniden kodlanıp `{Uploads}\artwork\` altına yazılır (medya klasörüne değil). Poster yalnızca posteri, backdrop backdrop ve thumb'ı değiştirir.
  - Otomatiğe dönüş: kullanıcı görselleri silinir, ArtworkBatch kuyruğa alınır.

### 6.6 Fotoğraf hattı (ADR-0020)

```
Scan → Photo MediaItem + MediaFile
 → PhotoExif   : MetadataExtractor → PhotoMetadata (TakenAtLocal, kamera, lens, ISO, odak, yön, GPS)
                 EXIF tarihi yoksa: dosya oluşturma/değiştirme tarihi (kaynak bilgisiyle işaretlenir)
 → PhotoThumb  : SkiaSharp (SKCodec.EncodedOrigin ile yön düzeltme)
                 grid.webp 400 px kısa kenar · view.webp 2048 px uzun kenar
                 GIF: ilk kare (görüntüleyicide orijinal animasyon sunulur)
Galerideki videolar → Video MediaItem → normal Probe + Artwork hattı
```

- Zaman çizelgesi `PhotoMetadata.TakenAtLocal` alanından yıl ve ay gruplamasıyla oluşturulur. Fotoğraf ve videolar tek sorguda gelir (TPH sayesinde).
- Desteklenmeyen formatlar (HEIC, RAW) taranır, "desteklenmeyen format" olarak listelenir ve thumbnail üretilmez.
- **Uygulama (Phase 8):** `PhotoProcessingService` (`PhotoExifBatch` işi) + `SkiaPhotoImaging`; `grid` Artwork (Thumb, Source = PhotoFile) olarak kaydedilir, `view` ilk açılışta `/api/photos/{id}/view` ile üretilir (ADR-0020 güncellemesi). Arayüz `/photos/{id}` (zaman çizelgesi, keyset) ve `/photos/{id}/albums`; görüntüleyici `gallery.js`. Ayrıntı: [Photos.md](Photos.md).

### 6.7 Oynatma kararı ve transcoding (ADR-0019)

**İstemci profili:** Oynatıcı açılırken JS, `MediaSource.isTypeSupported` ve `canPlayType` ile desteklenen container ve codec'leri (h264, hevc, av1, vp9, aac, ac3, eac3, opus, flac; mp4, webm, matroska) ölçer ve `ClientProfile` olarak gönderir. Sonuç tarayıcı oturumu boyunca `sessionStorage`'da tutulur.

**`PlaybackDecisionService` (saf kod):**

```
Girdi: MediaFile + akışlar, seçili ses/altyazı, ClientProfile, kullanıcı limitleri, sunucu durumu
1. Container + video + ses destekleniyor, altyazı metin tabanlı veya yok, bitrate limit altında → DirectPlay
2. Video destekleniyor ama container veya ses desteklenmiyor → DirectStream (HLS fMP4; video kopyalanır, ses gerekirse AAC'ye çevrilir)
3. Diğer durumlar (video codec, bitrate, görüntü tabanlı altyazı burn-in) → Transcode
Çıktı: Karar + gerekçe listesi (yönetici ekranında ve loglarda görünür)
```
- **Uygulama (İB 7.2):** `PlaybackDecisionService` (saf kod) + `PlaybackStartService` → `POST /api/playback/{itemId}/start` (`X-MM-Request`, erişim filtresi; yanıt: yöntem, yerelleştirilmiş gerekçeler, DirectPlay'de akış adresi). Profil anahtarları: kapsayıcı `mp4/webm/matroska`, video `h264/hevc/av1/vp9` (+`-10` 10 bit), ses `aac/mp3/ac3/eac3/opus/flac/vorbis`; `canPlayType` boş değilse desteklenir. Kullanıcı sınırları `CanTranscode` ve `MaxStreamingBitrate` (kbps). Yalnızca ses olan dosya doğrudan veya hiç; analiz edilmemiş dosya doğrudan denenir. Karar `Information` düzeyinde gerekçeleriyle loglanır.

**Direct Play:** `GET /api/stream/{fileId}`. `Results.File(..., enableRangeProcessing: true)`, `FileOptions.Asynchronous | SequentialScan` ile açılan stream.

**HLS oturumu (`TranscodeSessionManager`):**

- `POST /api/playback/{itemId}/start`: Karar verilir; DirectStream veya Transcode ise bir oturum açılır: `Transcoding\{sessionId}\`.
- FFmpeg: `-ss {başlangıç} -i dosya … -f hls -hls_segment_type fmp4 -hls_time 6 -hls_playlist_type event -start_number {n}`.
- **Sarma:** İstenen segment üretilmiş aralığın dışındaysa FFmpeg durdurulur ve yeni `-ss` ve `-start_number` ile yeniden başlatılır.
- **Heartbeat:** Oynatıcı 10 saniyede bir ilerleme gönderir. 60 saniye sinyal gelmezse oturum kapatılır, süreç sonlandırılır ve dizin silinir.
- **Eşzamanlılık:** `SemaphoreSlim(MaxTranscodes)`. Sınır doluysa DirectStream denenir, o da mümkün değilse kullanıcıya "sunucu meşgul" mesajı gösterilir.
- **Disk:** Oturum başlamadan önce geçici dizinde en az 5 GB (ayarlanabilir) boş alan olduğu kontrol edilir.
- **Windows Job Object:** Bütün FFmpeg süreçleri `JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE` bayraklı bir job'a atanır. Sunucu süreci ölürse FFmpeg süreçleri de işletim sistemi tarafından sonlandırılır. Başlangıçta `Transcoding\` dizinindeki artık dosyalar temizlenir.
- **Encoder (ADR-0006):** `EncoderDetector` başlangıçta `ffmpeg -f lavfi -i color=black:s=256x144 -frames:v 1 -c:v h264_nvenc -f null -` komutunu çalıştırır. Başarılıysa NVENC kullanılabilir. Profiller: `Orijinal`, `1080p 10 Mbps`, `720p 4 Mbps`, `480p 1.5 Mbps`.
- **HLS segment endpoint'i:** `GET /api/hls/{sessionId}/{file}`. Oturum sahibinin kimliği doğrulanır ve dosya adı `^(index\.m3u8|init\.mp4|seg_\d+\.m4s)$` kalıbıyla sınırlanır.
- **Uygulama (İB 7.4, ADR-0019 güncellemesi):** `HlsSessionManager` (Infrastructure, `IStreamingSessions`) + `HlsSessionJanitor` (15 sn'de bir süpürme, başlangıçta artık dizinler). DirectStream: `-c:v copy` (HEVC'de `-tag:v hvc1`), ses kopya veya stereo AAC 192k, fMP4 EVENT listesi, `temp_file`; FFmpeg oturum dizininde çalışır. Sarma üretilmiş aralığın dışındaysa oynatıcı yeni oturum ister ve ekranda `başlangıç + currentTime` gösterir. Uçlar: `GET /api/hls/{id}/{dosya}` (yalnızca sahibi, ad kalıbı, dosya üretilene kadar en fazla 20 sn bekleme), `POST /api/hls/{id}/ping` ve `/stop`. Sınırlar `MediaManager:Streaming` (segment 6 sn, zaman aşımı 60 sn, en fazla 6 oturum, kullanıcı başına 2, en az 5 GB boş alan). İstemci: hls.js 1.7.4 light (ADR-0004), `import()` ile yalnızca gerektiğinde.
- **Uygulama (İB 7.5):** Transcode da HLS oturumudur. Encoder `MediaManager:Streaming:Encoder` (`auto` → NVENC varsa `h264_nvenc` + `-hwaccel cuda`, yoksa `libx264 veryfast`); NVENC ilk segmentten önce biterse oturum libx264 ile yeniden dener. Hedef `TranscodeProfiles` (Application): sınır yoksa kaynak çözünürlüğü ve kaynağın 1,5 katı bit hızı (4–40 Mbps); sınır = min(hesabın `MaxStreamingBitrate`, oynatıcıda seçilen kalite) → 1080p 10 / 720p 4 / 480p 1,5 Mbps. H.264 8 bit (`format=yuv420p`), VBR (`maxrate` 1,5×, `bufsize` 2×), 6 sn'de bir zorunlu anahtar kare. Görüntü tabanlı altyazı `overlay` ile gömülür. Eşzamanlı dönüştürme sınırı `MaxTranscodes` (2); dolunca "sunucu meşgul". HDR → SDR tone mapping oynatmada v1 kapsamı dışı (HDR kaynak soluk görünür). Hesabın dönüştürme izni ve bit hızı sınırı kullanıcı düzenleme ekranında.
- **Uygulama (İB 7.6):** Ses parçası paneli; tarayıcı yalnızca varsayılan parçayı (varsayılan işaretli, yoksa ilk) çalar, başka parça seçilirse karar `AudioTrackNotDefault` gerekçesiyle DirectStream olur (o parçayla remux, kaldığı yerden). Son seçilen ses dili ve altyazı dili (veya "kapalı") tarayıcıda `localStorage`'da tutulur ve sonraki açılışta uygulanır; eşleşme yoksa varsayılan kurallar.
- **Uygulama (İB 7.7):** `MediaSegment` (Intro/Outro/Recap, dosya başına türden bir tane) elle işaretlenir: oynatıcı panelinde düzenleyicilere (K2) başlangıç/bitiş = o anki konum, kaydet/sil (`POST /api/segments/{fileId}/{tür}` ve `/clear`); bölümde "sezona uygula" aynı zamanları sezonun bu türden işareti olmayan, yeterince uzun bölümlerine yazar. Oynatıcı işaretli bölüm içindeyken "İntro'yu atla / Özeti atla / Jeneriği atla". Sıradaki bölüm (`PlaybackProgressService.GetFollowingEpisodeAsync`: sezon/bölüm sırası, özel bölümler hariç) kartı outro başlayınca, outro yoksa bölüm bitince açılır; 10 sn geri sayım, "Şimdi oynat" ve "İptal". Outro'dan geri sarılınca kart kapanır; ayarlar paneli açıkken (işaretleme sırasında) açılmaz.
- **Uygulama (İB 7.8):** `PlaybackMonitor` (singleton, bellek): oynatma başlangıcı kaydı açar (yöntem, gerekçeler, video işlenişi: dosya/kopya/NVENC/libx264), ilerleme raporu canlı tutar, 60 sn sinyal yoksa düşer. `/admin/streams` (SuperAdmin/Admin; başkalarına 404) `ActiveStreamsService` ile listeler. Kullanıcı ve yönetici belgesi: `docs/Transcoding.md`.

**Altyazılar:** `GET /api/subs/{fileId}/{streamIndex}.vtt`. Metin tabanlı gömülü veya harici altyazılar ilk istekte FFmpeg ile WebVTT'ye çevrilir ve cache'lenir. Altyazı zaman kaydırma istemci tarafında yapılır (cue zamanları JS ile kaydırılır). Görüntü tabanlı altyazılar Transcode kararını tetikler.
- Uygulama (İB 7.3): `GET /api/subs/{fileId}/embedded/{streamIndex}` ve `/external/{subtitleId}` (`SubtitleService` erişim filtresi + `SubtitleConversions` singleton: `{Cache}\subtitles\{dosya}\{parça}-{kaynak sürümü}.vtt`, aynı parça bir kez, en fazla 2 FFmpeg). Harici dosya UTF-8 değilse `MediaManager:Subtitles:FallbackEncoding` (varsayılan CP1254) ile okunur; en fazla 10 MB. Görüntü tabanlı altyazı 422. Oynatıcı: `<track>`, varsayılan seçim zorunlu → varsayılan işaretli → kapalı; C ve CC düğmesi; ±10 sn kaydırma (cue zamanları, 0,5 sn adım); cue'lar alttan 4 satır yukarıda (kontrol çubuğu).

**İlerleme:** `POST /api/progress` (`X-MM-Request: 1` zorunlu). Eşik kuralları `UserItemData.ReportProgress` (Domain) içindedir; `WatchThresholds` yapılandırmadan (`MediaManager:Playback`) gelir. Süre istemciden değil, analiz sonucundan alınır. Oynatıcı tarafı: `wwwroot/js/player-progress.js` (kaldığı yerden başlatma; 10 sn'de bir, duraklatma, bitiş ve sayfa kapanışında `fetch keepalive` ile rapor). Kullanıcı `ICurrentUser` ile çözülür; Phase 3'te geçici `LocalDevelopmentUser`, İB 5.3'te oturum kullanıcısı.

### 6.8 Arama (ADR-0021)

- `TextFolding.Fold(string)` (Domain/Common; kütüphane adı benzersizliği de aynı fonksiyonu kullanır): küçük harfe çevirme ve katlama: ı/i/İ/I → i, ş → s, ğ → g, ç → c, ö → o, ü → u, ß → ss, ä → a. Aksanlar da kaldırılır (NFD + combining işaretlerinin silinmesi).
- FTS5 sanal tablosu `search_index(item_id UNINDEXED, kind UNINDEXED, library_id UNINDEXED, text)`. `text` alanı katlanmış başlık, orijinal başlık, kişiler, türler, etiketler ve fotoğraf klasör adlarından oluşur. Tokenizer: `unicode61 remove_diacritics 2`.
- Sorgu da aynı katlamadan geçer; önek araması yapılır (`term*`). Sonuçlar `AccessibleItems` ile kesiştirilir.
- **Sıralama:** `SortTitle` sütununda özel collation kullanılır. `MM_TR` collation'ı her bağlantı açılışında `SqliteConnection.CreateCollation` ile kaydedilir ve `CompareInfo(tr-TR)` ile `IgnoreCase` karşılaştırma yapar.
- İndeks kayıt sırasında güncellenir. `SearchIndexInterceptor`, kaydedilen öğe, dosya (albüm adı) ve kişi/tür/etiket bağlantılarına ait satırları aynı bağlantıda (varsa aynı transaction içinde) yeniden yazar. İndeks boşsa uygulama başlarken kurulur; bu, yükseltme yolunu karşılar.
- **Uygulama (İB 9.1):**
  - `SearchExpression`: metni katlar, en fazla 8 sözcük alır ve önek araması kurar. Kullanıcı FTS5 sözdizimi geçiremez.
  - `SearchService`: FTS eşleşmelerini `MediaAccess` ile kesiştirir, türe göre filtreler, ilgiye, ada, yıla ya da eklenme tarihine göre sıralar. Kişiler `NormalizedName` üzerinden bulunur.
  - Sayfa `/search?q=&kind=&sort=` adresindedir; arama formu üst çubukta da bulunur.
  - Sezonlar ve ekstralar sonuçlarda listelenmez.

### 6.9 SQLite ayarları (ADR-0017)

Her bağlantı açılışında bir interceptor çalışır:

- `PRAGMA journal_mode=WAL`
- `PRAGMA busy_timeout=5000`
- `PRAGMA foreign_keys=ON`
- `PRAGMA synchronous=NORMAL`
- `MM_TR` collation kaydı

Ayrıca:

- **Yazma kapısı:** Arka plan toplu yazmaları `IDbWriteGate` (`SemaphoreSlim(1)`) üzerinden sırayla yapılır. Web isteklerinin küçük yazmaları (ilerleme, favori) kapıya girmez; `busy_timeout` bunlar için yeterlidir.
- **Bakım:** Günlük `PRAGMA optimize`, haftalık `PRAGMA wal_checkpoint(TRUNCATE)`, isteğe bağlı `VACUUM`.
- **Bölünmüş sorgular (İB 6.5a):** Birden çok koleksiyon yükleyen sorgular varsayılan olarak bölünür (`QuerySplittingBehavior.SplitQuery`, `SqliteDatabase.Configure`). Öğe + dosyalar + türler + kişiler gibi yüklemelerde kartezyen çoğalma ve EF uyarısı olmaz.

### 6.10 Backup

- `VACUUM INTO` ile tutarlı bir snapshot alınır ve `PRAGMA integrity_check` ile denetlenir.
- Ardından tek bir zip oluşturulur (`mm-backup-{yyyyMMdd-HHmmss}.zip`). İçeriği: `manifest.json`, veritabanı, `appsettings.Local.json`, `keys\` dizini, `Uploads\` ve parola belirlenmişse taşınabilir anahtar.
- Bitmiş zip yeniden açılır ve içindeki veritabanı doğrulanır.
- Biçim, taşınabilir anahtar ve saklama ADR-0035'tedir. Manuel ve zamanlanmış yedek `JobKind.Backup` işidir; saklama politikası son N yedektir; yedek dizini ayarlanabilir (kütüphane klasörü olamaz).
- **Restore (İB 10.5, ADR-0036):** Yalnızca SuperAdmin başlatabilir. Akış:
  1. Yedek doğrulanır.
  2. Bakım modu açılır; yeni istekler 503 ve bakım sayfası alır.
  3. Mevcut durumun yedeği alınır (`PreRestore`).
  4. Yedek `Data\restore\` klasörüne hazırlanır. Başka makinede anahtarlar taşınabilir anahtardan yerel DPAPI ile yeniden korunur.
  5. Uygulama kendini yeniden başlatır: konsolda yeni süreç başlar; hizmet modunda süreç 75 çıkış koduyla kapanır ve kurtarma ayarı devreye girer.
  6. Açılışta dosyalar, veritabanı açılmadan yerine konur.
  7. Migration'lardan sonra geri yükleme sonlandırılır: audit kaydı yazılır ve gerekirse bütün kullanıcıların 2FA'sı sıfırlanır.

---

## 7. Başlatma, port ve ağ

1. Komut satırı argümanları ayrıştırılır (`reset-admin` → CLI yolu).
2. Veri dizinleri hazırlanır (`AppPathsResolver` → `AppPaths`). Varsayılan yol üretimde `C:\ProgramData\MediaManager`, `Development` ortamında `C:\ProgramData\MediaManager-Dev`. Yapılandırma sırası: `appsettings.json` → `appsettings.{Env}.json` → `Data\appsettings.Local.json` → ortam değişkenleri → komut satırı. Veri kökü (`MediaManager:Storage:DataRoot`) Local dosyasından okunmaz, çünkü Local dosyası bu kökün içindedir. Kökün sırası (ADR-0037): yapılandırmada açıkça verilen kök → varsayılan kökteki `location.json` dosyasında seçilen kök → varsayılan kök.
3. Serilog başlatılır (`Logs\mm-.log`, günlük rotasyon, 30 gün saklama).
4. Migration öncesi otomatik backup alınır (bekleyen migration varsa), ardından migration uygulanır.
5. **PortSelector:** Port yapılandırmada sabitlenmişse yalnızca o port denenir. Sabitlenmemişse 11977, 12977, … 19977 sırasıyla `TcpListener` ile denenir ve ilk boş port seçilir. Kestrel o porta bağlanır. Seçilen port log, konsol ve Server Information sayfasında gösterilir.
6. **Dinleme adresi:** Phase 2–4'te yalnızca `127.0.0.1` ve `::1`, HTTP. Phase 5'ten (İB 5.8) sonra yalnızca HTTPS: üretimde `0.0.0.0` ve `::`, Development ortamında yalnızca loopback (`MediaManager:Network:ListenOnLocalNetwork` ile değiştirilebilir; kullanıcı kararı, 2026-11-30). Sertifika Kestrel başlarken yüklenir veya üretilir (`ServerCertificates`).
7. **`LocalNetworkOnlyMiddleware`:** Pipeline'da CorrelationId ve istek logundan hemen sonra gelir (reddedilen istekler de loglansın diye); diğer bütün adımlardan öncedir. `RemoteIpAddress` (IPv4-mapped IPv6 normalize edilerek) loopback, özel ağ aralığı veya sunucunun kendi arayüzleriyle aynı IPv6 önekinde değilse 403 döner ve olay loglanır (Risks.md S4). `X-Forwarded-For` başlığı dikkate alınmaz (reverse proxy yok).
8. FFmpeg bulunur (`FfmpegLocator`: önce `MediaManager:FFmpeg:Directory`, boşsa PATH; göreli PATH girdileri yok sayılır) ve sürüm (en az 7.0) ile NVENC kontrol edilir. Kontrol arka planda başlar, açılışı engellemez; sonuç loglara ve `/health` çıktısına yansır. NVENC kullanılamıyorsa FFmpeg'in verdiği neden (ör. sürücü sürümü) de raporlanır.
9. Arka plan servisleri başlatılır: kesilen işler kurtarılır, `Transcoding\` temizlenir.

---

## 8. UI/UX tasarım konsepti (madde 11)

### 8.1 Görsel kimlik: "Gece Seansı"

Hedef duygu: karanlık bir sinema salonu. İçerik (poster, kare, fotoğraf) ışık kaynağıdır, arayüz geri çekilir.

| Öğe | Öneri |
|---|---|
| Arka plan | Derin lacivert-siyah `#0B0E14`; yüzeyler `#121722`, `#1A2030` |
| Vurgu rengi | **Kehribar `#F2B544`** (sinema salonu ışığı). Plex'in turuncusu, Netflix'in kırmızısı ve Jellyfin'in mor-mavisinden ayrışır |
| İkincil vurgu | Buz mavisi `#7FB4FF` (bağlantılar, odak halkası) |
| Durum renkleri | Bootstrap renkleri koyu temaya göre ayarlanmış tonlarda |
| Tipografi | **Inter** (OFL, yerel). Başlıklar sıkı harf aralıklı 600–700 ağırlık, gövde metni 400 |
| Köşeler | Kartlarda 0.75 rem, butonlarda 0.5 rem, poster köşeleri hafif yuvarlak |
| Hareket | 150–250 ms kısa geçişler; `prefers-reduced-motion` desteklenir |
| Açık tema | Kırık beyaz `#F6F4EF` zemin, aynı kehribar vurgu (koyu tonu) |

Renkler yalnızca `Styles/_tokens.scss` dosyasındadır; marka değişikliği tek dosyadan yapılır. Ayrıntılı değerler ve kararlar: ADR-0028.

**Sass hattı (İB 4.1):**
- AspNetCore.SassCompiler (gömülü Dart Sass) her build'de `Styles/app.scss` dosyasını `wwwroot/css/app.css` olarak derler. Ayarlar `sasscompiler.json` dosyasındadır: her yapılandırmada sıkıştırılmış çıktı, source map yok, `GenerateScopedCss: false` (CSS isolation yasak). Tek argüman seti zorunludur. Debug ve Release aynı dosyaya yazar ve Dart Sass güncel dosyayı yeniden derlemez; bu yüzden farklı ayarlar yayına yanlış çıktı taşır.
- Bootstrap'in kendi Sass uyarıları `--quiet-deps` ile susturulur. `@import` kullanım dışı uyarısı da `--silence-deprecation=import` ile susturulur; Bootstrap 5.3 `@import` ile yazıldığı için bu zorunludur. Kendi kodumuzdaki Sass uyarıları MSBuild uyarısı olarak görünür, hatalar build'i kırar.
- Derleme aracı ve Sass kaynakları yayına girmez (`PrivateAssets=all`, çalışma zamanı izleyicisi kapalı).
- Çalışma zamanındaki tema değişimi `--mm-*` CSS değişkenleriyle yapılır: varsayılan değerler `:root` ve `[data-bs-theme=dark]` seçicilerinde, açık tema değerleri `[data-bs-theme=light]` seçicisindedir. Bootstrap değişkenleri iki tema için de Sass'ta ayarlanır.
- `FrontendRulesTests` kaynak dosyaları denetler: tema katmanı dışında CSS dosyası olamaz, `<style>` bloğu olamaz, `style` attribute'u yalnızca `--mm-*` değişkenleri için kullanılabilir, harici kaynağa başvuru olamaz. `ThemeAssetsTests` ise CSS içindeki her `url()` adresinin yerel olarak sunulduğunu doğrular.

### 8.2 Ekranlar

- **Kabuk:** Masaüstünde daraltılabilir sol sidebar (ikon + etiket, kütüphaneler dinamik listelenir), üstte arama ve profil menüsü. Mobilde üst bar ve alt navigasyon (Ana Sayfa, Ara, Kütüphaneler, Fotoğraflar, Profil). Kütüphane listesi offcanvas içinde açılır.
- **Ana sayfa:** Tam genişlikte hero alanı (devam edilecek içerik veya son eklenen; backdrop üzerinde alttan karartma gradyanı, başlık ve Devam Et/Oynat butonları). Altında yatay şeritler: *Devam Et*, *Sıradaki Bölümler*, *Son Eklenen Filmler*, *Son Eklenen Bölümler*, *Bu Gün Geçmişte* (aynı gün ve aydaki eski fotoğraflar; tamamen yerel).
- **Detay sayfası:** Tam ekran backdrop, solda poster, sağda başlık. Bilgi rozetleri: yıl, süre, 4K/HDR/5.1, sürüm seçici. Butonlar: Oynat/Devam Et (ilerleme göstergeli), İzlendi, Favori, Listeye Ekle, Düzenle. Dizilerde sezon sekmeleri ve bölüm kartları (thumb, ilerleme çubuğu, süre).
- **Oynatıcı:** Siyah tam ekran. Kontroller 3 saniye hareketsizlikten sonra gizlenir. Altta zaman çubuğu ve kontroller, üstte geri ve başlık. Sağdan açılan panelde ses, altyazı, kalite ve hız seçenekleri. "İntro'yu Atla" düğmesi ve "Sıradaki Bölüm" kartı (son 30 saniye).
  - Uygulama (İB 7.1): `/play/{id}?file=` (PlayerLayout, kabuk yok), `player.js` (özel kontroller, ←/→ 10 sn, ↑/↓ ses, Space/K, F, M, Esc; 3 sn hareketsizlikte gizlenme; tam ekran, PiP, hız 0,5–2×, bölüm listesi ve konum çubuğu işaretleri). JavaScript yoksa tarayıcının denetimleri kalır. Ses düzeyi `localStorage`'da. İçerik, dizi ve ana sayfa oynat düğmeleri bu sayfaya gider.
- **Fotoğraflar:** Ay ve yıl başlıkları yapışkan (sticky) olarak kalır. Kare ızgara görünümü (sabit oran, `object-fit: cover`) ve sayfa kaydırıldıkça yükleme. Görüntüleyici: siyah zemin, ok tuşları ve kaydırma ile gezinme, alttan açılan EXIF paneli, slayt gösterisi.
- **Yönetim paneli:** Aynı kabuk, daha yoğun düzen. İstatistik kartları, tablolar, iş ilerleme çubukları. Medya kaynakları sayfasında her klasör için durum rozeti (Çevrimiçi / Çevrimdışı / Erişim Yok).
- **Durumlar:**
  - Boş içerik için illüstrasyonsuz sade boş durum ekranı (`EmptyState`).
  - Bilgi ve başarı bildirimleri için toast (`Toast`): sunucuda görünür çizilir, `shell.js` 6 sn sonra kapatır, fare ya da odak üzerindeyken bekler. Hatalar toast ile değil, ilgili formun yanında gösterilir (kalıcı ve okunabilir olsun diye).
  - Çevrimdışı içerikte gri filtre ve "Çevrimdışı" rozeti (`OfflineBadge`). Öğenin çevrimiçi bir klasörde mevcut dosyası yoksa `MediaCard.IsOffline` değeri doğrudur.
  - Yüklenme iskeleti (Bootstrap placeholder) henüz yok: Static SSR sayfaları akış (streaming) kullanmadığı için yükleme ara durumu oluşmuyor. İlk akışlı veya interaktif sayfayla birlikte eklenecek.
- **Hata sayfaları (İB 4.5, CLAUDE.md §4):**
  - İşlenmeyen istisna `UseExceptionHandler("/error")` ile yakalanır. Kullanıcı yalnızca yerelleştirilmiş mesajı ve korelasyon kimliğini görür; yığın izi loga yazılır.
  - `ErrorLayout` veritabanına erişmez. Hata veritabanından kaynaklansa bile hata sayfası çizilebilir.
  - Eşleşmeyen sayfa adresleri `/error/{kod}` adresine yeniden yürütülür; 404 için kabuk içindeki `NotFound` sayfası gösterilir. Bu yalnızca tarayıcı sayfa isteklerinde (GET/HEAD, `Accept: text/html`) olur; `/api`, `/health` ve framework yolları kendi gövdesiz durum kodlarını korur.
  - `UseRouting()` hata ara katmanlarından sonra açıkça çağrılır, aksi halde yeniden yürütme uç noktayı yeniden seçemez.
  - `X-Correlation-ID` başlığı `OnStarting` ile yeniden yazılır, çünkü hata işleyicisi yanıt başlıklarını temizler.

Tema sınıfları onaylı maketten (`docs/design/gece-seansi/`) `Styles/theme/` klasörüne taşınmıştır:
- Kabuk: `.mm-shell`, `.mm-sidebar`, `.mm-nav-link`, `.mm-topbar`, `.mm-bottom-nav`.
- Sahne: `.mm-hero`, `.mm-backdrop`, `.mm-detail-hero`.
- Şerit ve kartlar: `.mm-shelf`, `.mm-poster`, `.mm-thumb`, `.mm-square`, `.mm-art`.
- İlerleme: `.mm-progress`, `.mm-resume-bar`, `.mm-job-bar`; doluluk `--mm-progress` ile verilir.
- Oynatıcı: `.mm-player*`, `.mm-seek`; değişkenleri `--mm-progress`, `--mm-buffered` ve `--mm-chapter`.
- Galeri: `.mm-photo-grid`.
- Yönetim: `.mm-stat`, `.mm-status-dot`.
- Düğmeler: `.btn-mm`, `.btn-glass`.

Yeni bir sınıf eklenmeden önce, aynı sonucun Bootstrap sınıflarıyla elde edilip edilemeyeceği değerlendirilir.

Bu konseptin görsel maketi İB 4.0'da onaylandı (ADR-0028).

### 8.3 Bootstrap JS ve Blazor (ADR-0022)

- Static SSR sayfalarında Bootstrap bileşenleri `data-bs-*` öznitelikleriyle kullanılır. Bootstrap modal, dropdown, collapse ve offcanvas için olay yetkilendirmesi (event delegation) yaptığından, enhanced navigation ile değişen DOM'da da çalışırlar.
- Başlatma gerektiren bileşenler (tooltip, popover) kullanılmaz. Bunların yerine `title` özniteliği ve Bootstrap'in görünür metin desenleri tercih edilir.
- Interactive Server bileşenlerinde modal, toast ve dropdown durumu **Blazor tarafından** yönetilir. Bootstrap'in yalnızca CSS sınıfları kullanılır, Bootstrap JS çağrılmaz. Böylece DOM'u iki taraf aynı anda değiştirmez.
- Tema (ADR-0030): Tercih `mm.theme` çerezindedir. Koyu ve açık tema sunucuda `data-bs-theme` olarak çizilir. Sistem modunda `wwwroot/js/theme-init.js` `<head>` içinde eşzamanlı çalışır (inline script yok, CSP `self` ile uyumlu); `prefers-color-scheme` değerini ilk boyamadan önce uygular, değişiklikleri izler ve enhanced navigation sonrasında değeri korur. Böylece sayfa açılırken tema yanıp sönmez.
- Offcanvas içindeki bağlantılar `data-enhance-nav="false"` ile tam sayfa yüklemesi yapar. Enhanced navigation DOM'u yamadığında Bootstrap'in body'ye eklediği arka plan katmanı ekranda kalabiliyor (İB 4.2).
- "İçeriğe atla" bağlantısı geçerli sayfanın yolunu içerir (`<base href="/">` nedeniyle). `data-enhance-nav="false"` ile tarayıcının yerel fragment gezinmesine bırakılır, çünkü Blazor yalnızca kaydırır ve odağı taşımaz. Hedef `<main id="main-content" tabindex="-1">` olduğundan odak ana içeriğe geçer (İB 4.2, tarayıcıda doğrulandı).
- Menü daraltma durumu `mm.sidebar` çerezindedir. Sunucu ilk çizimde sınıfı verir, `shell.js` yalnızca tıklamada sınıfı ve çerezi değiştirir; böylece sayfa açılırken ve enhanced navigation sırasında menü zıplamaz.

### 8.4 Erişilebilirlik ve yerelleştirme

- Her sayfada "İçeriğe atla" bağlantısı, görünür odak halkası (buz mavisi), anlamlı `aria-label`'lar ve oynatıcıda tam klavye desteği (Space, ←/→ 10 sn, ↑/↓ ses, F tam ekran, M sessiz, C altyazı).
- Kontrast: Kehribar dolgu (düğme, ilerleme) `--mm-accent`, kehribar metin `--mm-accent-text` kullanır. Açık temada metin tonu koyu kehribar `#8F5F00`'dır; bütün metin çiftleri AA'yı geçer (ADR-0028 Ek).
- Yerelleştirme (ADR-0029): Özellik bazlı `.resx` dosyaları, `IStringLocalizer<T>`; nötr kaynak dili Türkçe. Kültür sırası: kullanıcı tercihi (İB 5.3) → `.AspNetCore.Culture` çerezi → varsayılan `tr-TR`; tarayıcı dili (`Accept-Language`) kullanılmaz. Dil seçimi `POST /culture` (antiforgery, yalnızca yerel dönüş adresi). Boyut, süre ve tarih gösterimi `DisplayFormat` üzerinden. Kaynaklar: `UiText` (kabuk ve ortak), `MediaText` (sayfalar), `EnumText` (enum adları, hata ve iş mesajı kalıpları; ADR-0031). Application/Domain katmanı metin değil kod döndürür; arayüz çevirir.

---

## 9. Windows 11 dağıtım stratejisi (madde 12, ADR-0024)

| Konu | Karar |
|---|---|
| Yayın biçimi | `dotnet publish -c Release -r win-x64 --self-contained`. Tek dosya (single-file) değil, klasör halinde: SkiaSharp ve SQLite native DLL'leri yanında olur |
| Çalışma modları | (1) Konsol: geliştirme ve deneme. (2) **Windows Service** (`UseWindowsService`): üretim. Tray uygulaması v1 kapsamında değil |
| Servis hesabı | Sanal hesap `NT SERVICE\MediaManager` (NAS yok, K6). Kurulum script'i, medya klasörlerine bu hesap için okuma izni verir. İleride NAS eklenirse servis kullanıcının hesabıyla çalıştırılabilir (`-ServiceAccount`, test edilmedi olarak belgelenir) |
| Güvenlik duvarı | **Program bazlı** gelen kuralı (`MediaManager.Web.exe`), yalnızca Private profil ve RemoteAddress = LocalSubnet. Port bazlı kural kullanılmaz, çünkü port geri düşmesinde kural bozulur. İsteğe bağlı giden bağlantı engelleme kuralı: Risks.md T2 |
| HTTPS sertifikası | Yerel kök CA (RSA 3072, 10 yıl) + onunla imzalı sunucu sertifikası (RSA 3072, 800 gün, SAN: `localhost`, makine adı, `makine.local`, loopback ve yerel IPv4 adresleri); süre, ad veya adres değişince açılışta otomatik yenilenir (ADR-0025 güncellemesi, İB 5.8). `Data\cert\` altında PFX; parolalar Data Protection ile şifreli. Kök sertifikanın açık anahtarı `/certificate` adresinden indirilir; cihazlara ekleme adımları `Installation.md`'de. Kullanıcının kendi sertifikasını yüklemesi Phase 10 |
| install.ps1 | Yönetici yetkisi kontrolü → `C:\Program Files\MediaManager` dizinine kopyalama → ProgramData dizinlerini ve ACL'leri oluşturma → servisi oluşturma (otomatik başlatma, hata durumunda yeniden başlatma) → güvenlik duvarı kuralı → servisi başlatma → health check → adresi ekrana yazma |
| update.ps1 | Yerel zip veya publish klasöründen çalışır. Servisi durdurur → veritabanını yedekler → mevcut sürümü `Application.prev\` dizinine taşır → yeni sürümü kopyalar → servisi başlatır → health check. Başarısızsa önceki sürüme geri döner |
| uninstall.ps1 | Servisi ve güvenlik duvarı kuralını kaldırır, uygulama dosyalarını siler. Veri dizinine **dokunmaz** (`-RemoveData` parametresi verilirse ve onay alınırsa siler) |
| Dış bağlantı | Scriptler ve uygulama internete bağlanmaz |

---

## 10. Paketler (ADR-0026)

NuGet'te 2026-11-29 tarihinde kontrol edildi. Sürümler Phase 2'de `Directory.Packages.props` dosyasında sabitlenir, lisanslar paket meta verisinden doğrulanıp `docs/Third-Party-Licenses.md` dosyasına yazılır.

| Paket | Sürüm | Lisans | Proje | Amaç |
|---|---|---|---|---|
| Microsoft.EntityFrameworkCore | 11.0.0 | MIT | Application | Soyutlamalar (ADR-0007) |
| Microsoft.EntityFrameworkCore.Sqlite | 11.0.0 | MIT | Infrastructure | SQLite provider |
| Microsoft.AspNetCore.Identity.EntityFrameworkCore | 11.0.0 | MIT | Infrastructure | Identity store |
| Microsoft.Extensions.Hosting.WindowsServices | 11.0.0 | MIT | Web | Windows Service |
| System.IO.Hashing | 11.0.0 | MIT | Infrastructure | XxHash64 parmak izi |
| Serilog.AspNetCore | 11.0.0 | Apache-2.0 | Web | Loglama |
| Serilog.Sinks.File | 7.0.0 | Apache-2.0 | Web | Dosya logu |
| QRCoder | 1.9.0 | MIT | Infrastructure | 2FA QR (SVG) |
| SkiaSharp | 4.158.0 | MIT | Infrastructure | Görsel işleme |
| MetadataExtractor | 2.9.3 | Apache-2.0 | Infrastructure | EXIF |
| AspNetCore.SassCompiler | 1.108.1 | MIT | Web (derleme zamanı) | Sass → CSS (gömülü Dart Sass) |
| xunit.v3 | 4.0.3 | Apache-2.0 | tests | Test |
| NSubstitute | 6.2.0 | BSD-3-Clause | tests | Mock |
| Microsoft.AspNetCore.Mvc.Testing | 11.0.0 | MIT | Web.Tests | WebApplicationFactory |

Statik istemci kaynakları (depoya kopyalanır): Bootstrap 5.3.x (MIT), Bootstrap Icons (MIT), hls.js (Apache-2.0), Inter font (OFL-1.1).

**Bilinçli olarak eklenmeyenler:**

- *FluentValidation:* Blazor formlarında DataAnnotations ve domain kuralları yeterli. İhtiyaç doğarsa önerilir.
- *Mapperly:* Başlangıçta manuel mapping yeterli.
- *Ayrı SignalR istemcisi:* ADR-0023.
- *Hangfire / Quartz:* ADR-0016.

---

## 11. Tur 2 karar noktaları (karara bağlandı, 2026-11-29)

| # | Soru | Karar |
|---|---|---|
| **K1** | Test yardımcıları için `tests/MediaManager.Testing` projesi | **Kabul.** Yalnızca test projeleri referans verir; `src/` için "Shared projesi yok" kuralı geçerli kalır |
| **K2** | FamilyAdmin yetki tablosu (§5.5) | **Kabul**, tablodaki gibi |
| **K3** | Gerçek zamanlı bildirimler Blazor Interactive Server circuit'i üzerinden (ADR-0023) | **Kabul** |
| **K4** | Görsel kimlik: lacivert-siyah + kehribar + Inter | **Kabul.** Phase 4 başında maketle kesinleşir |
| **K5** | Phase 2–4 localhost'ta HTTP, Phase 5'ten itibaren HTTPS (ADR-0025) | **Kabul** |
| **K6** | NAS var mı? | **NAS yok.** Medya kaynakları yerel ve USB diskler. Servis varsayılan sanal hesapla (`NT SERVICE\MediaManager`) çalışır. UNC yolu desteği kodda kalır (P0 §6), ama v1'de bu senaryo için test ortamı yoktur; `-ServiceAccount` seçeneği belgelenir ve "test edilmedi" olarak işaretlenir |
