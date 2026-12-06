# Üçüncü Taraf Bileşenler ve Lisanslar

Her paket eklendiği iş biriminde bu dosyaya işlenir (CLAUDE.md §2, ADR-0026). Lisanslar, indirilen paketin `.nuspec` meta verisinden doğrulanır.

Uygulama tamamen çevrimdışı çalışır (ADR-0003). Uygulama projelerinin (`src/`) telemetri ve izleme paketlerine bağımlı olmadığı `OfflineDependencyTests` ile her test çalıştırmasında doğrulanır.

---

## Uygulama (src/)

| Paket | Sürüm | Lisans | Proje | Eklendiği İB | Amaç |
|---|---|---|---|---|---|
| Serilog.AspNetCore | 11.0.0 | Apache-2.0 | Web | 2.2 | Loglama, istek logu |
| Serilog.Sinks.File | 7.0.0 | Apache-2.0 | Web | 2.2 | Dosyaya log, rotasyon |
| Microsoft.Extensions.Hosting.WindowsServices | 11.0.0 | MIT | Web | 11.4 | Windows hizmeti olarak çalışma (ADR-0024); dolaylı: System.ServiceProcess.ServiceController, System.Diagnostics.EventLog (MIT). Ağ erişimi yok |

| AspNetCore.SassCompiler | 1.108.1 | MIT | Web (`PrivateAssets=all`, yalnızca build varlıkları) | 4.1 | Derleme zamanında Sass → CSS. Gömülü Dart Sass 1.108.1 (MIT) ve Dart çalışma zamanı (BSD-3-Clause) yalnızca build sırasında çalışır; yayına ve çalışan uygulamaya girmez, ağ erişimi yapmaz |

| Microsoft.EntityFrameworkCore | 11.0.0 | MIT | Application | 2.4 | EF Core soyutlamaları (ADR-0007) |
| Microsoft.EntityFrameworkCore.Sqlite | 11.0.0 | MIT | Infrastructure | 2.4 | SQLite provider |
| Microsoft.EntityFrameworkCore.Design | 11.0.0 | MIT | Infrastructure (`PrivateAssets=all`) | 2.4 | Yalnızca migration üretimi; yayına girmez |

| Microsoft.AspNetCore.Identity.EntityFrameworkCore | 11.0.0 | MIT | Infrastructure | 5.1 | Identity EF Core store (ADR-0013, ADR-0032); dolaylı: Microsoft.Extensions.Identity.Stores ve Microsoft.Extensions.Identity.Core 11.0.0 (MIT). Ağ erişimi yok |

| SkiaSharp | 4.158.0 | MIT | Infrastructure | 3.3 | Görsel boyutlandırma, kırpma, WebP kodlama, parlaklık ölçümü (ADR-0020); dolaylı: SkiaSharp.NativeAssets.Win32 ve .macOS 4.158.0 (MIT; Skia: BSD-3-Clause). Yayında yalnızca win-x64 native kütüphanesi kullanılır |
| MetadataExtractor | 2.9.3 | Apache-2.0 | Infrastructure | 8.1 | Fotoğraf EXIF okuma (ADR-0020); dolaylı: XmpCore 6.1.10.1 (BSD-3-Clause). Ağ erişimi yok |
| QRCoder | 1.9.0 | MIT | Infrastructure | 5.6 | 2FA kurulumunda `otpauth://` QR kodu, sunucuda SVG olarak (Architecture §5.3). Ağ erişimi yok. Dolaylı: System.Drawing.Common 6.0.0 (MIT; SVG üretiminde kullanılmaz) |
| System.IO.Hashing | 11.0.0 | MIT | Infrastructure | 6.3 | Taşınan dosya tespiti için XxHash64 parmak izi (ADR-0018). Bağımlılığı yok |

EF Core dolaylı bağımlılıkları: `Microsoft.EntityFrameworkCore.{Abstractions, Analyzers, Relational, Sqlite.Core}` 11.0.0, `Microsoft.Data.Sqlite.Core` 11.0.0, `Microsoft.Extensions.{Caching.Memory, DependencyInjection, Logging, DependencyModel}` 11.0.0 (MIT), `SQLitePCLRaw.{bundle_e_sqlite3, config.e_sqlite3, core, provider.e_sqlite3}` 3.0.5 (Apache-2.0), **SQLite** 3.53.4 native kütüphane (public domain; FTS5 dahil). Design paketinin derleme zamanı bağımlılıkları (Microsoft.CodeAnalysis.*, Microsoft.Build.Framework, Humanizer.Core, Mono.TextTemplating, System.Composition.* vb., hepsi MIT) uygulamaya dahil edilmez.

Serilog dolaylı bağımlılıkları: `Serilog` 4.4.0, `Serilog.Extensions.Hosting` 11.0.0, `Serilog.Extensions.Logging` 11.0.0, `Serilog.Settings.Configuration` 11.0.0, `Serilog.Formatting.Compact` 3.0.0, `Serilog.Sinks.Console` 6.1.1, `Serilog.Sinks.Debug` 3.0.0 (hepsi Apache-2.0), `Microsoft.Extensions.DependencyModel` 11.0.0 (MIT). Hiçbiri ağ bağlantısı kurmaz.

## Geliştirme araçları

| Araç | Sürüm | Lisans | Kurulum | Amaç |
|---|---|---|---|---|
| dotnet-ef | 11.0.0 | MIT | Global .NET aracı (kullanıcı onayıyla, 2026-11-29) | Migration üretimi |

## Test araçları (tests/) — yalnızca geliştirme

| Paket | Sürüm | Lisans | Eklendiği İB | Not |
|---|---|---|---|---|
| xunit.v3 | 4.0.3 | Apache-2.0 | 2.1 | Test çatısı; Microsoft.Testing.Platform üzerinde çalışır |
| Microsoft.AspNetCore.Mvc.Testing | 11.0.0 | MIT | 2.6 | WebApplicationFactory (uçtan uca testler); dolaylı: Microsoft.AspNetCore.TestHost, Microsoft.Extensions.Hosting 11.0.0 (MIT) |

Dolaylı bağımlılıklar (xunit.v3 üzerinden): `xunit.v3.*` (Apache-2.0), `xunit.analyzers` 2.3.0 (Apache-2.0), `Microsoft.Testing.Platform*` 2.5.2 (MIT), `Microsoft.Testing.Extensions.TrxReport.Abstractions` 2.5.2 (MIT), `Microsoft.Win32.Registry` 5.0.0 (MIT), `System.Security.AccessControl` 6.0.1 (MIT), `Microsoft.Bcl.AsyncInterfaces` 6.0.0 (MIT), **`Microsoft.Testing.Extensions.Telemetry` 2.5.2 (MIT)** ve **`Microsoft.ApplicationInsights` 2.23.0 (MIT)**.

> **Telemetri uyarısı:** Microsoft.Testing.Platform, test çalıştırılırken Microsoft'a kullanım telemetrisi gönderebilir. Bu yalnızca geliştirme makinesindeki test çalıştırmalarını etkiler; uygulamaya dahil değildir. Kapatmak için geliştirme makinesinde şu kullanıcı ortam değişkenleri tanımlanır (ayrıntı: `docs/Development-Guide.md`, İB 2.6):
> `TESTINGPLATFORM_TELEMETRY_OPTOUT=1` ve `DOTNET_CLI_TELEMETRY_OPTOUT=1`

## Statik istemci kaynakları (wwwroot)

| Bileşen | Sürüm | Lisans | Konum | Eklendiği İB | Kaynak ve doğrulama |
|---|---|---|---|---|---|
| Bootstrap (bundle JS) | 5.3.9 | MIT | `src/MediaManager.Web/wwwroot/lib/bootstrap-5.3.9/js/` | 3.4 | GitHub twbs/bootstrap `v5.3.9` sürümü, `bootstrap-5.3.9-dist.zip` (SHA-256 `13F7BB777406D87CFD4F34CF285AA586DB085DB526E1669594D0954C4B119259`). Derlenmiş CSS İB 4.1'de kaldırıldı; CSS artık Sass kaynaklarından üretilir |
| Bootstrap (Sass kaynakları) | 5.3.9 | MIT | `src/MediaManager.Web/Styles/vendor/bootstrap-5.3.9/` (`scss/` + `LICENSE`) | 4.1 | GitHub twbs/bootstrap `v5.3.9` kaynak arşivi (SHA-256 `AB6AD985B34456E57E800AEA1D3BB65536956B4A85C599D7DC9878EA6FCCAC2C`). Değiştirilmeden kullanılır. Derlenen `css/app.css` içindeki URL'ler yalnızca lisans yorumu ve `data:` SVG `xmlns` bildirimleridir |
| Bootstrap Icons (webfont) | 1.13.2 | MIT | `src/MediaManager.Web/wwwroot/lib/bootstrap-icons-1.13.2/` (`bootstrap-icons.min.css`, `fonts/*.woff2`, `fonts/*.woff`) | 4.1 | GitHub twbs/icons `v1.13.2`, `bootstrap-icons-1.13.2.zip` (SHA-256 `37D3A6AFA8156002AD14D93C3E9B5EFCD2744A6982995566C8F754FC10D18832`). CSS yalnızca göreli `fonts/` yollarına başvurur |
| Inter (değişken yazı tipi) | 4.1 | SIL OFL 1.1 | `src/MediaManager.Web/wwwroot/lib/inter-4.1/` (`InterVariable.woff2`, `InterVariable-Italic.woff2`, `LICENSE.txt`) | 4.1 | GitHub rsms/inter `v4.1`, `Inter-4.1.zip` (SHA-256 `9883FDD4A49D4FB66BD8177BA6625EF9A64AA45899767DDE3D36AA425756B11E`). `@font-face` tanımı tema katmanındadır (`Styles/theme/_fonts.scss`) |

| hls.js (light, ES modülü) | 1.7.4 | Apache-2.0 | `src/MediaManager.Web/wwwroot/lib/hls.js-1.7.4/` (`hls.light.min.mjs`, `LICENSE`) | 7.4 | GitHub video-dev/hls.js `v1.7.4` sürümü, `release.zip` (SHA-256 `933978CE8EC55B80216C2447B22D5C22C388A086612B88EE8382B3F70BD80165`); dosya SHA-256 `3D82A88CF9AE0D9AAAB3CBE9FF6ECBB64BB89C54A399C34AE9BF8B559BAEB20F`. ADR-0004 istisnası; yalnızca oynatıcı sayfasında, gerektiğinde (`import()`) yüklenir. Çalışma zamanında ağ isteği yapmaz (tek URL bir şema kimliği), worker kapalı (`enableWorker: false`) |
