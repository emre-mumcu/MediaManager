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
