# Üçüncü Taraf Bileşenler ve Lisanslar

Her paket eklendiği iş biriminde bu dosyaya işlenir (CLAUDE.md §2, ADR-0026). Lisanslar, indirilen paketin `.nuspec` meta verisinden doğrulanır.

Uygulama tamamen çevrimdışı çalışır (ADR-0003). Uygulama projelerinin (`src/`) telemetri ve izleme paketlerine bağımlı olmadığı `OfflineDependencyTests` ile her test çalıştırmasında doğrulanır.

---

## Uygulama (src/)

| Paket | Sürüm | Lisans | Proje | Eklendiği İB | Amaç |
|---|---|---|---|---|---|
| Serilog.AspNetCore | 11.0.0 | Apache-2.0 | Web | 2.2 | Loglama, istek logu |
| Serilog.Sinks.File | 7.0.0 | Apache-2.0 | Web | 2.2 | Dosyaya log, rotasyon |

Dolaylı bağımlılıklar: `Serilog` 4.4.0, `Serilog.Extensions.Hosting` 11.0.0, `Serilog.Extensions.Logging` 11.0.0, `Serilog.Settings.Configuration` 11.0.0, `Serilog.Formatting.Compact` 3.0.0, `Serilog.Sinks.Console` 6.1.1, `Serilog.Sinks.Debug` 3.0.0 (hepsi Apache-2.0), `Microsoft.Extensions.DependencyModel` 11.0.0 (MIT). Hiçbiri ağ bağlantısı kurmaz.

## Test araçları (tests/) — yalnızca geliştirme

| Paket | Sürüm | Lisans | Eklendiği İB | Not |
|---|---|---|---|---|
| xunit.v3 | 4.0.3 | Apache-2.0 | 2.1 | Test çatısı; Microsoft.Testing.Platform üzerinde çalışır |

Dolaylı bağımlılıklar (xunit.v3 üzerinden): `xunit.v3.*` (Apache-2.0), `xunit.analyzers` 2.3.0 (Apache-2.0), `Microsoft.Testing.Platform*` 2.5.2 (MIT), `Microsoft.Testing.Extensions.TrxReport.Abstractions` 2.5.2 (MIT), `Microsoft.Win32.Registry` 5.0.0 (MIT), `System.Security.AccessControl` 6.0.1 (MIT), `Microsoft.Bcl.AsyncInterfaces` 6.0.0 (MIT), **`Microsoft.Testing.Extensions.Telemetry` 2.5.2 (MIT)** ve **`Microsoft.ApplicationInsights` 2.23.0 (MIT)**.

> **Telemetri uyarısı:** Microsoft.Testing.Platform, test çalıştırılırken Microsoft'a kullanım telemetrisi gönderebilir. Bu yalnızca geliştirme makinesindeki test çalıştırmalarını etkiler; uygulamaya dahil değildir. Kapatmak için geliştirme makinesinde şu kullanıcı ortam değişkenleri tanımlanır (ayrıntı: `docs/Development-Guide.md`, İB 2.6):
> `TESTINGPLATFORM_TELEMETRY_OPTOUT=1` ve `DOTNET_CLI_TELEMETRY_OPTOUT=1`

## Statik istemci kaynakları (wwwroot)

Henüz yok. Bootstrap 5.3.x, Bootstrap Icons, hls.js ve Inter ilgili iş birimlerinde eklenecek.
