# Geliştirici Kılavuzu

MediaManager'ı geliştirme makinesinde derlemek, çalıştırmak ve test etmek için gerekenler. Kalıcı kurallar [CLAUDE.md](../CLAUDE.md), mimari [Architecture.md](Architecture.md), güncel durum [Status.md](Status.md) dosyasındadır.

---

## 1. Gereksinimler

| Bileşen | Sürüm | Not |
|---|---|---|
| Windows | 11 | Uygulama yalnızca Windows'ta çalışır (`net11.0-windows`) |
| .NET SDK | 11.0.100 | `global.json` ile sabitlenmiştir (`rollForward: latestFeature`) |
| FFmpeg / FFprobe | ≥ 7.0 (geliştirme makinesinde 9.0.2) | `C:\FFmpeg\bin`, PATH'te. Uygulama FFmpeg'i dağıtmaz ve indirmez |
| dotnet-ef | 11.0.0 | Global araç: `dotnet tool install --global dotnet-ef --version 11.0.0` (yalnızca migration üretimi için) |
| NVIDIA sürücüsü | ≥ 610.00 | İsteğe bağlı; NVENC için gerekli. Yoksa yazılım encoder'ı (libx264) kullanılır |
| IDE | — | Gerekmez; `dotnet` CLI yeterlidir. Visual Studio, Rider veya VS Code kullanılabilir |

Node.js, Docker veya başka bir harici araç **gerekmez**.

### Telemetriyi kapatma

Test platformu ve `dotnet` CLI varsayılan olarak Microsoft'a kullanım telemetrisi gönderebilir. Bu, uygulamayı değil yalnızca geliştirme araçlarını etkiler. Geliştirme makinesinde kullanıcı ortam değişkenleri olarak tanımlayın:

```powershell
[Environment]::SetEnvironmentVariable('TESTINGPLATFORM_TELEMETRY_OPTOUT', '1', 'User')
[Environment]::SetEnvironmentVariable('DOTNET_CLI_TELEMETRY_OPTOUT', '1', 'User')
```

---

## 2. Sık kullanılan komutlar

Bütün komutlar depo kökünden çalıştırılır.

| Amaç | Komut |
|---|---|
| Derleme | `dotnet build MediaManager.slnx` |
| Bütün testler | `dotnet test --solution MediaManager.slnx` |
| Tek test projesi | `dotnet test --project tests\MediaManager.Infrastructure.Tests` |
| Testi ada göre süzme | `dotnet test --project tests\MediaManager.Web.Tests -- --filter-method "*Health*"` |
| Uygulamayı çalıştırma | `dotnet run --project src\MediaManager.Web` → `https://127.0.0.1:11977` (İB 5.8'den beri yalnızca HTTPS; tarayıcı uyarısını önlemek için `Data\cert\ca.cer` bu bilgisayarda güvenilir köklere eklenebilir) |
| Sağlık durumu | `https://127.0.0.1:11977/health` (JSON; İB 5.4'ten beri yönetici girişi gerekir) |
| Yeni migration | `dotnet ef migrations add P<faz>_<İB>_<Ad> --project src\MediaManager.Infrastructure --startup-project src\MediaManager.Infrastructure --output-dir Persistence\Migrations` |

Notlar:

- Test çalıştırıcısı **Microsoft.Testing.Platform**'dur (`global.json` → `test.runner`). VSTest komut satırı seçenekleri geçerli değildir.
- Derleme uyarıları hata sayılır. Kullanılmayan `using`, kültür belirtilmeyen `ToString()`/`ToLower()` ve `StringComparison` belirtilmeyen karşılaştırmalar derlemeyi durdurur (CLAUDE.md §4).
- **Stil:** `src\MediaManager.Web\Styles\app.scss` her build'de `wwwroot\css\app.css` olarak derlenir (AspNetCore.SassCompiler, ayar: `sasscompiler.json`). Ayrı bir araç kurulmaz. `app.css` git'e girmez; elle düzenlenmez. Renk ve font gibi marka değerleri `Styles\_tokens.scss`, tema sınıfları `Styles\theme\` altındadır. `Styles\vendor\` (Bootstrap Sass) değiştirilmez. Sass uyarısı build uyarısı, Sass hatası build hatası olarak görünür.
- Bileşen/sayfa CSS dosyası, `<style>` bloğu ve statik `style` attribute'u yasaktır; çalışma zamanı değerleri `style="--mm-progress: 42%"` biçiminde verilir. `FrontendRulesTests` bunu denetler (CLAUDE.md §6).
- **CSP (İB 5.8):** Sunucuda çizilen sayfalarda `style` özniteliği de kullanılmaz (CSP `style-src 'self'`).
  - İlerleme gibi değerler tema sınıflarıyla (`.mm-fill-0` … `.mm-fill-100`) verilir.
  - JS ile güncellenen değerler CSSOM üzerinden (`element.style.setProperty`) yazılır.
  - `SecurityHeadersTests`, sayfalarda satır içi betik ve stil olmadığını denetler.
- **Yerel ağdan deneme:** Development ortamında uygulama yalnızca bu bilgisayarı dinler. Telefonla denemek için `appsettings.Development.json` içine `"MediaManager": { "Network": { "ListenOnLocalNetwork": true } }` eklenir. İlk çalıştırmada Windows Güvenlik Duvarı izin ister.
- Migration'lar uygulama başlarken otomatik uygulanır; veritabanı varsa önce `Backups\mm-premigration-*.db` yedeği alınır. Migration dosyaları elle düzenlenmez (`.editorconfig`'de üretilmiş kod olarak işaretlidir).
- Model değişip migration eklenmezse `Model_matches_the_latest_migration` testi başarısız olur.

---

## 3. Çalışma ortamı ve dizinler

`dotnet run`, `launchSettings.json` üzerinden **Development** ortamında çalışır.

| Ortam | Veri kökü |
|---|---|
| Development | `C:\ProgramData\MediaManager-Dev` |
| Production | `C:\ProgramData\MediaManager` |
| Testler | Her test için `%TEMP%\mm-*` altında geçici dizin (sonra silinir) |

Alt dizinler: `Data` (veritabanı, `keys`, `appsettings.Local.json`), `Cache`, `Uploads`, `Transcoding`, `Backups`, `Logs`.

### Yapılandırma anahtarları

Öncelik sırası: `appsettings.json` → `appsettings.{Ortam}.json` → `Data\appsettings.Local.json` → ortam değişkenleri → komut satırı.

| Anahtar | Varsayılan | Açıklama |
|---|---|---|
| `MediaManager:Storage:DataRoot` | Ortama göre (yukarıda) | Mutlak yol. `appsettings.Local.json`'dan okunmaz |
| `MediaManager:Storage:CacheDirectory` | `{DataRoot}\Cache` | Mutlak yol |
| `MediaManager:Storage:TranscodingDirectory` | `{DataRoot}\Transcoding` | Mutlak yol; ayrı diske taşınabilir |
| `MediaManager:Storage:BackupDirectory` | `{DataRoot}\Backups` | Mutlak yol |
| `MediaManager:Network:Port` | Boş = 11977 → 12977 → … → 19977 | Doluysa sabit portta otomatik geçiş yapılmaz |
| `MediaManager:FFmpeg:Directory` | Boş = PATH | `ffmpeg.exe` ve `ffprobe.exe`'nin bulunduğu dizin |
| `MediaManager:ProductName` | MediaManager | Arayüzde görünen ürün adı |
| `MediaManager:Artwork:FrameSeconds` | 60 | Kapak karesinin zaman noktası (saniye); 2 dk'dan kısa videolarda sürenin %10'u |
| `MediaManager:Playback:ResumeMinimumPercent` | 5 | Bu yüzdenin altında izlenen içerik "Devam Et"e eklenmez |
| `MediaManager:Playback:CompletedPercent` | 90 | Bu yüzdeye ulaşan içerik izlendi sayılır (geçersiz eşiklerde uygulama açılmaz) |
| `Serilog:MinimumLevel:*` | Information (Development: Debug) | Log seviyeleri |

Komut satırı örneği: `dotnet run --project src\MediaManager.Web -- --MediaManager:Network:Port=8080`

Phase 2–4 boyunca uygulama yalnızca `127.0.0.1` ve `::1` adreslerini dinler (kimlik doğrulama yok, ADR-0025).

---

## 4. Test yazma

Kurallar CLAUDE.md §7'dedir. Pratik ayrıntılar:

| İhtiyaç | Kullanılacak yardımcı | Nerede |
|---|---|---|
| Gerçek SQLite veritabanı (pragma'lar ve MM_TR dahil) | `TestDatabase.CreateAsync()` | `tests/MediaManager.Testing` |
| Geçici dizin | `TemporaryDirectory` | `tests/MediaManager.Testing` |
| Sentetik video | `SyntheticMediaGenerator.TryCreate()` + `SyntheticProfile` | `tests/MediaManager.Testing` |
| FFmpeg varlığı | `FfmpegTestEnvironment` | `tests/MediaManager.Testing` |
| Uygulamanın tamamı (uçtan uca) | `MediaManagerWebFactory` | `tests/MediaManager.Web.Tests/Infrastructure` |

- **İptal token'ı:** Async çağrılara `TestContext.Current.CancellationToken` verilir; xUnit analizörü (xUnit1051) bunu derlemede zorunlu kılar. Sınıflarda `private static CancellationToken Ct => TestContext.Current.CancellationToken;` deseni kullanılır.
- **FFmpeg gerektiren testler** FFmpeg yoksa atlanır: `Assert.SkipWhen(generator is null, FfmpegTestEnvironment.SkipReason);`. Başka bir FFmpeg dizini için `MM_TEST_FFMPEG_DIR` ortam değişkeni kullanılabilir.
- **Sentetik profiller:** `Mp4H264Aac` (Direct Play), `MkvH264Ac3` (Direct Stream), `MkvHevc10BitWithSubtitle` (Transcode + Türkçe SRT), `MkvMultiAudio` (tur + eng), `BlackFirstHalf` (kapak karesi seçimi). `CreateTruncatedAsync` yarıda kalmış kopyalamayı taklit eden bozuk bir MP4 üretir. Videolar 160×90, 10 fps; 150 sn'lik bir video yaklaşık bir saniyede üretilir.
- **Uçtan uca testler:** `MediaManagerWebFactory` her örnekte kendi geçici veri kökünü kullanır; gerçek ProgramData dizinlerine dokunmaz. TestServer istemci IP'si atamadığı için istekler loopback'ten geliyor sayılır; başka bir kaynak adres `X-Test-Remote-Address` başlığıyla taklit edilir. Ek ayar: `new MediaManagerWebFactory().WithSetting("MediaManager:FFmpeg:Directory", ...)`.
- **InMemory EF provider kullanılmaz.**

### TestVideo klasörü

Depo kökündeki `TestVideo/` klasörü kişisel test videoları içindir:

- `.gitignore`'dadır; **asla commit edilmez**.
- İçeriği silinmez veya değiştirilmez.
- Otomatik testler bu klasöre bağımlı olamaz. Onu kullanan isteğe bağlı testler klasör yoksa veya boşsa atlanır.
- İsteğe bağlı uçtan uca test (tarama → analiz → kapak, gerçek videolarla):

  ```powershell
  $env:MM_RUN_TESTVIDEO = '1'
  $env:MM_TEST_EXPORT_DIR = 'C:\Temp\mm-posterler'   # isteğe bağlı: üretilen posterler buraya kopyalanır
  dotnet test --project tests\MediaManager.Web.Tests -- --filter-method "*Personal_test_videos*"
  ```

  Test geçici bir veri dizininde çalışır; `TestVideo/` yalnızca okunur.
- Elle deneme için uygulamada kütüphane klasörü olarak gösterilebilir (Phase 3'ten itibaren).

### Arayüz metni ve dil ekleme (ADR-0029)

- Kullanıcıya görünen her metin `src\MediaManager.Web\Resources\` altındaki bir `.resx` dosyasından gelir. Anahtar biçimi `Bileşen.Anlam` şeklindedir (ör. `LanguagePicker.Label`). Bileşende `@inject IStringLocalizer<UiText> T` → `@T["LanguagePicker.Label"]`.
- Yeni anahtar üç dosyaya birden eklenir: `UiText.resx` (Türkçe), `UiText.en.resx`, `UiText.de.resx`. Eksik çeviri veya boş değer `ResourceFilesTests` testini kırar.
- Yeni özellik kaynağı: `Resources\` altında işaret sınıfı (`public sealed class LibraryText`) ve aynı adla üç `.resx` dosyası.
- Yeni dil: her `.resx` için `*.{dil}.resx`, `AppCultures.Supported` listesine kültür ve `Directory.Build.props` içindeki `SatelliteResourceLanguages`.
- Boyut, süre ve tarih gösterimi için `DisplayFormat` kullanılır; `ToString()` çağrılarında kültür açıkça belirtilir.

---

## 5. Paket ekleme

1. Gerekçe: paket gerçekten gerekli mi, yerleşik bir çözüm var mı?
2. Sürüm `Directory.Packages.props` dosyasına eklenir (Central Package Management); projede sürümsüz `PackageReference` kullanılır.
3. Lisans `.nuspec` meta verisinden doğrulanır ve [Third-Party-Licenses.md](Third-Party-Licenses.md) dosyasına yazılır (dolaylı bağımlılıklar dahil).
4. Paket çalışma zamanında ağ erişimi (telemetri dahil) gerektirmemelidir (ADR-0003). `OfflineDependencyTests`, `src/` lock dosyalarında bilinen telemetri paketlerini yakalar.
5. Lock dosyaları (`packages.lock.json`) commit'lenir.

Yasaklı paketler: MediatR, AutoMapper, FluentAssertions, Moq, Hangfire, Quartz, ImageSharp (CLAUDE.md §2, ADR-0026).

---

## 6. Sorun giderme

| Belirti | Neden / Çözüm |
|---|---|
| "Varsayılan port 11977 kullanımda; 12977 portu seçildi" | Başka bir örnek veya uygulama 11977'yi kullanıyor. Beklenen davranış |
| "Yapılandırmada sabitlenen port … kullanımda" | `MediaManager:Network:Port` sabit ve dolu; portu kullanan uygulamayı kapatın veya ayarı değiştirin |
| `/health` → nvenc `Degraded`, "Required: 13.1 Found: 13.0" | NVIDIA sürücüsü eski (≥ 610.00 gerekli). Sürücüyü güncelleyin; kodda değişiklik gerekmez |
| `/health` → ffmpeg `Unhealthy` | `ffmpeg.exe`/`ffprobe.exe` bulunamadı. PATH'i veya `MediaManager:FFmpeg:Directory` ayarını kontrol edin |
| `dotnet test` "VSTest target is no longer supported" | `global.json`'daki `test.runner` ayarı silinmiş; geri ekleyin |
| Konsolda Türkçe karakterler bozuk | Konsol kod sayfası UTF-8 değil. Log dosyaları her zaman UTF-8'dir |
