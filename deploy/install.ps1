#Requires -RunAsAdministrator
#Requires -Version 5.1
<#
.SYNOPSIS
    MediaManager'ı Windows hizmeti olarak kurar (ADR-0024, İB 11.4). İnternete bağlanmaz.

.DESCRIPTION
    1. Uygulama dosyalarını kurulum klasörüne kopyalar.
    2. "MediaManager" hizmetini sanal hesapla (NT SERVICE\MediaManager), gecikmeli otomatik başlatmayla oluşturur.
    3. Hizmet çökerse veya yeniden başlatma isterse (geri yükleme sonrası, çıkış kodu 75) kurtarma eylemiyle yeniden başlatılır.
    4. Veri dizinine yalnızca SYSTEM, Administrators ve hizmet hesabı erişir (Risks S7).
    5. Medya klasörlerine hizmet hesabı için yalnızca okuma izni verir. Uygulama medya klasörlerine yazmaz.
    6. Güvenlik duvarında yalnızca Özel (Private) ağ profilinde ve yerel alt ağdan gelen bağlantılara izin verir (Risks S4).
       -BlockOutbound verilirse uygulama ve FFmpeg için internete giden bağlantıları engeller (karar T2; varsayılan kapalı).

.PARAMETER MediaFolder
    Hizmetin okuyacağı medya klasörleri. Sonradan klasör eklemek için grant-media-access.ps1 kullanılır.

.PARAMETER FfmpegDirectory
    ffmpeg.exe ve ffprobe.exe klasörü (ör. C:\FFmpeg\bin). Hizmet hesabına okuma izni verilir; -BlockOutbound kuralları da bu dosyalar için eklenir.
    Uygulamadaki yol ayarı Sunucu bilgisi ekranından yapılır.

.EXAMPLE
    .\install.ps1 -MediaFolder 'D:\Filmler', 'E:\Fotoğraflar' -FfmpegDirectory 'C:\FFmpeg\bin'
#>
[CmdletBinding()]
param(
    [string] $SourceDirectory = (Join-Path $PSScriptRoot 'app'),
    [string] $InstallDirectory = (Join-Path $env:ProgramFiles 'MediaManager'),
    [string] $DataRoot = (Join-Path $env:ProgramData 'MediaManager'),
    [string[]] $MediaFolder = @(),
    [string] $FfmpegDirectory,
    [switch] $BlockOutbound,
    [string] $ServiceName = 'MediaManager'
)

$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'common.ps1')

$exeSource = Join-Path $SourceDirectory $ExecutableName
if (-not (Test-Path $exeSource)) { throw "Uygulama dosyaları bulunamadı: $exeSource" }
if (Get-Service -Name $ServiceName -ErrorAction SilentlyContinue) { throw "'$ServiceName' hizmeti zaten kurulu. Güncellemek için update.ps1 kullanın." }

Write-Step "Uygulama dosyaları kopyalanıyor: $InstallDirectory"
Copy-AppFiles -From $SourceDirectory -To $InstallDirectory
$exe = Join-Path $InstallDirectory $ExecutableName

Write-Step "Hizmet oluşturuluyor: $ServiceName"
New-Service -Name $ServiceName -BinaryPathName "`"$exe`"" -DisplayName $ServiceName -StartupType Automatic | Out-Null
Invoke-Sc config $ServiceName "obj=" "NT SERVICE\$ServiceName" "start=" 'delayed-auto'
Invoke-Sc description $ServiceName 'Yerel ağ medya sunucusu ve fotoğraf galerisi.'
Set-RecoveryActions -ServiceName $ServiceName

# Varsayılan kök her zaman hazırlanır: seçim dosyası (location.json) oradadır ve hizmet onu yazabilmelidir (ADR-0037).
$defaultRoot = Get-DefaultDataRoot
foreach ($root in @($defaultRoot, $DataRoot) | Select-Object -Unique) {
    Write-Step "Veri dizini hazırlanıyor: $root"
    New-Item -ItemType Directory -Force -Path $root | Out-Null
    Protect-DataRoot -Path $root -ServiceName $ServiceName
}

if ($DataRoot -ne $defaultRoot) {
    Set-DataRootSelection -DataRoot $DataRoot
}

foreach ($folder in $MediaFolder) {
    Grant-ReadAccess -Path $folder -ServiceName $ServiceName
}

$ffmpegFiles = @()
if ($FfmpegDirectory) {
    Grant-ReadAccess -Path $FfmpegDirectory -ServiceName $ServiceName
    $ffmpegFiles = @('ffmpeg.exe', 'ffprobe.exe') | ForEach-Object { Join-Path $FfmpegDirectory $_ } | Where-Object { Test-Path $_ }
}

Write-Step 'Güvenlik duvarı kuralları ekleniyor'
Set-FirewallRules -Executable $exe -ServiceName $ServiceName -BlockOutbound:$BlockOutbound -OutboundPrograms $ffmpegFiles

Write-Step 'Hizmet başlatılıyor'
Start-Service -Name $ServiceName
$port = Wait-ForListening -ServiceName $ServiceName -TimeoutSeconds 120
if (-not $port) { throw "Hizmet başlamadı. Loglar: $(Join-Path $DataRoot 'Logs')" }

Show-NetworkProfileWarning
Write-Host ''
Write-Host "Kurulum tamamlandı. Bu bilgisayardan: https://localhost:$port" -ForegroundColor Green
Write-Host "Diğer cihazlardan: https://$($env:COMPUTERNAME):$port (sertifika rehberi: docs\Installation.md)"
