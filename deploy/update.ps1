#Requires -RunAsAdministrator
#Requires -Version 5.1
<#
.SYNOPSIS
    Kurulu MediaManager'ı yeni sürüme günceller; başarısız olursa önceki sürüme döner (ADR-0024, Risks S16). İnternete bağlanmaz.

.DESCRIPTION
    1. Hizmeti durdurur ve mevcut uygulama klasörünü "<kurulum>.previous" olarak saklar.
    2. Yeni dosyaları kopyalar ve hizmeti başlatır. Veritabanı şeması değişiyorsa uygulama önce Backups\mm-premigration-*.db yedeğini alır.
    3. Hizmet belirtilen sürede port dinlemezse (başlangıç veya migration hatası):
       hizmeti durdurur, önceki uygulama dosyalarını geri koyar, bu güncellemede alınan migration öncesi yedeği veritabanının yerine koyar
       ve eski sürümü başlatır.
    Veri dizinindeki ayarlar, kullanıcılar ve önbellek korunur.

.EXAMPLE
    .\update.ps1
#>
[CmdletBinding()]
param(
    [string] $SourceDirectory = (Join-Path $PSScriptRoot 'app'),
    [string] $ServiceName = 'MediaManager',
    [int] $StartTimeoutSeconds = 180
)

$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'common.ps1')

if (-not (Test-Path (Join-Path $SourceDirectory $ExecutableName))) { throw "Yeni sürümün dosyaları bulunamadı: $SourceDirectory" }
$installDirectory = Get-InstallDirectory -ServiceName $ServiceName
$previousDirectory = "$installDirectory.previous"
$dataRoot = Get-DataRoot -ServiceName $ServiceName
$database = Join-Path (Join-Path $dataRoot 'Data') $DatabaseFileName
$backups = Join-Path $dataRoot 'Backups'
$startedAt = Get-Date

Write-Step 'Hizmet durduruluyor'
Stop-ServiceAndWait -ServiceName $ServiceName

Write-Step "Mevcut sürüm saklanıyor: $previousDirectory"
Copy-AppFiles -From $installDirectory -To $previousDirectory

Write-Step 'Yeni sürüm kopyalanıyor'
Copy-AppFiles -From $SourceDirectory -To $installDirectory
if (Test-OutboundBlocked -ServiceName $ServiceName) {
    Write-Host '    giden bağlantı engeli korunuyor'
}

Write-Step 'Hizmet başlatılıyor'
Start-Service -Name $ServiceName -ErrorAction SilentlyContinue
$port = Wait-ForListening -ServiceName $ServiceName -TimeoutSeconds $StartTimeoutSeconds
if ($port) {
    Write-Host ''
    Write-Host "Güncelleme tamamlandı: https://localhost:$port" -ForegroundColor Green
    Write-Host "Önceki sürüm $previousDirectory klasöründe duruyor; sorun yoksa silinebilir."
    exit 0
}

Write-Warning "Yeni sürüm $StartTimeoutSeconds sn içinde başlamadı. Önceki sürüme dönülüyor. Loglar: $(Join-Path $dataRoot 'Logs')"
Stop-ServiceAndWait -ServiceName $ServiceName
Copy-AppFiles -From $previousDirectory -To $installDirectory

# Bu güncelleme sırasında migration öncesi yedek alındıysa, yeni şemaya geçmiş veritabanı eski sürümle açılamaz: yedek geri konur.
$snapshot = Get-ChildItem -Path $backups -Filter "$PreMigrationPrefix*.db" -ErrorAction SilentlyContinue |
    Where-Object LastWriteTime -ge $startedAt | Sort-Object LastWriteTime | Select-Object -First 1
if ($snapshot) {
    Write-Step "Veritabanı güncelleme öncesine döndürülüyor: $($snapshot.Name)"
    Copy-Item -Path $database -Destination "$database.failed-update" -Force
    Remove-Item -Path "$database-wal", "$database-shm" -Force -ErrorAction SilentlyContinue
    Copy-Item -Path $snapshot.FullName -Destination $database -Force
}

Start-Service -Name $ServiceName
$port = Wait-ForListening -ServiceName $ServiceName -TimeoutSeconds $StartTimeoutSeconds
if ($port) {
    Write-Warning "Önceki sürüme dönüldü ve hizmet çalışıyor: https://localhost:$port"
}
else {
    Write-Error "Önceki sürüm de başlamadı. Loglar: $(Join-Path $dataRoot 'Logs')"
}

exit 1
