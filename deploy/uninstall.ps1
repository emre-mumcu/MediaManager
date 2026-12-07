#Requires -RunAsAdministrator
#Requires -Version 5.1
<#
.SYNOPSIS
    MediaManager hizmetini, uygulama dosyalarını ve güvenlik duvarı kurallarını kaldırır (ADR-0024). Veri dizini korunur.

.DESCRIPTION
    Veri dizini (veritabanı, ayarlar, yedekler, loglar) silinmez; yeniden kurulumda aynı veriyle devam edilir.
    Medya dosyalarına hiçbir koşulda dokunulmaz. -RemoveData verilirse veri dizini de silinir; yedek dizini başka bir diske
    ayarlandıysa oradaki yedekler kalır.

.EXAMPLE
    .\uninstall.ps1
#>
[CmdletBinding(SupportsShouldProcess, ConfirmImpact = 'High')]
param(
    [string] $ServiceName = 'MediaManager',
    [switch] $RemoveData
)

$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'common.ps1')

$installDirectory = Get-InstallDirectory -ServiceName $ServiceName
$dataRoot = Get-DataRoot -ServiceName $ServiceName

Write-Step 'Hizmet durduruluyor ve kaldırılıyor'
Stop-ServiceAndWait -ServiceName $ServiceName
Invoke-Sc delete $ServiceName

Write-Step 'Güvenlik duvarı kuralları kaldırılıyor'
Remove-FirewallRules -ServiceName $ServiceName

Write-Step "Uygulama dosyaları siliniyor: $installDirectory"
Remove-Item -Path $installDirectory -Recurse -Force
Remove-Item -Path "$installDirectory.previous" -Recurse -Force -ErrorAction SilentlyContinue

if ($RemoveData -and $PSCmdlet.ShouldProcess($dataRoot, 'Veri dizinini (veritabanı, ayarlar, yedekler, loglar) kalıcı olarak sil')) {
    Write-Step "Veri dizini siliniyor: $dataRoot"
    Remove-Item -Path $dataRoot -Recurse -Force
    # Seçim dosyası kalırsa yeniden kurulum silinen köke yönelir. Daha önce kullanılan diğer kökler silinmez.
    Remove-Item -Path (Get-LocationFile) -Force -ErrorAction SilentlyContinue
}
else {
    Write-Host "Veri dizini korundu: $dataRoot"
}

Write-Host 'Kaldırma tamamlandı. Medya klasörlerindeki okuma izinleri zararsızdır; istenirse klasör özelliklerinden kaldırılabilir.' -ForegroundColor Green
