# Üçüncü Taraf Bileşenler ve Lisanslar

Her paket eklendiği iş biriminde bu dosyaya işlenir (CLAUDE.md §2, ADR-0026). Lisanslar, indirilen paketin `.nuspec` meta verisinden doğrulanır.

Uygulama tamamen çevrimdışı çalışır (ADR-0003). Uygulama projelerinin (`src/`) telemetri ve izleme paketlerine bağımlı olmadığı `OfflineDependencyTests` ile her test çalıştırmasında doğrulanır.

---

## Uygulama (src/)

| Paket | Sürüm | Lisans | Proje | Eklendiği İB | Amaç |
|---|---|---|---|---|---|
| Serilog.AspNetCore | 11.0.0 | Apache-2.0 | Web | 2.2 | Loglama, istek logu |
| Serilog.Sinks.File | 7.0.0 | Apache-2.0 | Web | 2.2 | Dosyaya log, rotasyon |

| Microsoft.EntityFrameworkCore | 11.0.0 | MIT | Application | 2.4 | EF Core soyutlamaları (ADR-0007) |
| Microsoft.EntityFrameworkCore.Sqlite | 11.0.0 | MIT | Infrastructure | 2.4 | SQLite provider |
| Microsoft.EntityFrameworkCore.Design | 11.0.0 | MIT | Infrastructure (`PrivateAssets=all`) | 2.4 | Yalnızca migration üretimi; yayına girmez |

| SkiaSharp | 4.158.0 | MIT | Infrastructure | 3.3 | Görsel boyutlandırma, kırpma, WebP kodlama, parlaklık ölçümü (ADR-0020); dolaylı: SkiaSharp.NativeAssets.Win32 ve .macOS 4.158.0 (MIT; Skia: BSD-3-Clause). Yayında yalnızca win-x64 native kütüphanesi kullanılır |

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
| Bootstrap (derlenmiş CSS + bundle JS) | 5.3.9 | MIT | `src/MediaManager.Web/wwwroot/lib/bootstrap-5.3.9/` | 3.4 | GitHub twbs/bootstrap `v5.3.9` sürümü, `bootstrap-5.3.9-dist.zip` (SHA-256 `13F7BB777406D87CFD4F34CF285AA586DB085DB526E1669594D0954C4B119259`). Dosyalardaki URL'ler yalnızca yorum ve SVG `xmlns` bildirimleridir; ağ isteği yapılmaz |

Bootstrap Sass kaynakları (İB 4.1'de tema katmanıyla), Bootstrap Icons, hls.js ve Inter ilgili iş birimlerinde eklenecek.
