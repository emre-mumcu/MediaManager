#Requires -RunAsAdministrator
#Requires -Version 5.1
<#
.SYNOPSIS
    Kütüphaneye yeni eklenen bir medya klasörü için MediaManager hizmetine okuma izni verir (İB 11.4).

.DESCRIPTION
    Hizmet sanal hesapla (NT SERVICE\MediaManager) çalışır ve yalnızca izin verilen klasörleri okuyabilir. Yalnızca okuma izni
    verilir; uygulama medya klasörlerine yazmaz. NTFS olmayan disklerde (exFAT/FAT32 USB) izin gerekmez.

.EXAMPLE
    .\grant-media-access.ps1 -Path 'F:\Diziler'
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)] [string[]] $Path,
    [string] $ServiceName = 'MediaManager'
)

$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'common.ps1')

foreach ($folder in $Path) {
    Grant-ReadAccess -Path $folder -ServiceName $ServiceName
}
