# ADR-0024: Dağıtım — self-contained Windows Service

- **Durum:** Kabul edildi · **Tarih:** 2026-11-29

## Karar
- `dotnet publish -r win-x64 --self-contained` ile klasör halinde yayın (single-file değil).
- Üretimde Windows Service (`UseWindowsService`), sanal hesap `NT SERVICE\MediaManager` (NAS yok). Kurulum script'i medya klasörlerine okuma izni verir.
- Güvenlik duvarı kuralı **program bazlıdır** ve yalnızca Private profilde geçerlidir.
- `install.ps1`, `update.ps1` (backup ve geri dönüş), `uninstall.ps1` (veri dizinini korur) internete bağlanmadan çalışır.

## Alternatifler
- **Framework-dependent:** Makinedeki .NET runtime güncellemelerine bağımlı olur; reddedildi.
- **Port bazlı güvenlik duvarı kuralı:** Port geri düşmesinde bozulur; reddedildi.

## Sonuçlar
Yayın klasörü yaklaşık 100–150 MB. .NET güncellemeleri uygulama güncellemesiyle birlikte gelir.

## Uygulama notları (İB 11.4, 2026-12-06)

- **Hizmet barındırma:** `Microsoft.Extensions.Hosting.WindowsServices`. Hizmet olarak çalışırken içerik kökü uygulama klasörüdür (çalışma dizini System32 olur).
- **Çıkış kodu:** Standart `WindowsServiceLifetime`, `Environment.ExitCode`'u hizmet denetimcisine iletmez. `ExitCodeServiceLifetime` kodu `ServiceBase.ExitCode`'a yazar. install.ps1 `sc failure` (5 sn / 10 sn / 60 sn yeniden başlatma) ve `sc failureflag 1` ayarlarını verir. Böylece geri yükleme sonrası çıkış kodu 75 (ADR-0036) hizmeti yeniden başlatır.
- **Yürütülebilir dosya adı:** `MediaManager.Web.exe`. Derleme adını değiştirmek test altyapısını (WebApplicationFactory, InternalsVisibleTo) etkileyeceği için ad korunur; belgeler buna göre düzeltildi.
- **Kilit dosyaları:** `RuntimeIdentifiers=win-x64`. Yayın, kilitli restore ile (`ContinuousIntegrationBuild=true`) yapılır (Risks S15).
- **Paket boyutu:** SkiaSharp'ın yerel sembol dosyası (~96 MB) ve XML dokümantasyon dosyaları yayından çıkarılır: klasör ~146 MB, zip ~63 MB. Uygulamanın kendi `.pdb` dosyaları kalır.
- **Betikler** (`deploy/`): `publish.ps1` (geliştirme), `install.ps1`, `update.ps1` (otomatik geri dönüş, migration öncesi veritabanı yedeğinin geri konması), `uninstall.ps1` (veri korunur), `grant-media-access.ps1`, ortak `common.ps1`. UTF-8 BOM ile kaydedilir (Windows PowerShell 5.1 Türkçe metinleri bozmasın).
- **Veri dizini ACL'i:** devralma kapalı; SYSTEM ve Administrators tam, hizmet hesabı değiştirme (Risks S7).
- **Giden engel** (karar T2, `-BlockOutbound`): uzak adres `Internet` anahtar sözcüğüyle sınırlanır; yerel ağ ve loopback etkilenmez.
