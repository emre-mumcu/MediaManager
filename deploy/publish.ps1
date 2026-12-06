#Requires -Version 5.1
<#
.SYNOPSIS
    Geliştirme bilgisayarında yayın paketi üretir (ADR-0024, İB 11.4): artifacts\MediaManager-<sürüm>-win-x64.zip

.DESCRIPTION
    Self-contained win-x64 yayın, kilitli restore ile (Risks S15: packages.lock.json dışında paket sürümü kullanılmaz).
    NuGet paketleri yerel önbellekte yoksa restore NuGet'e bağlanır; bu yalnızca derleme zamanıdır (ADR-0003).
    Paket içeriği: app\ (uygulama), kurulum betikleri ve kurulum/kullanım belgeleri.
#>
[CmdletBinding()]
param(
    [string] $Output = (Join-Path (Split-Path $PSScriptRoot) 'artifacts')
)

$ErrorActionPreference = 'Stop'
$repository = Split-Path $PSScriptRoot
[xml] $props = Get-Content (Join-Path $repository 'Directory.Build.props')
$version = ($props.Project.PropertyGroup | Where-Object { $_.Version } | Select-Object -First 1).Version
$name = "MediaManager-$version-win-x64"
$staging = Join-Path $Output $name

Remove-Item -Path $staging, "$staging.zip" -Recurse -Force -ErrorAction SilentlyContinue
& dotnet publish (Join-Path $repository 'src\MediaManager.Web') -c Release -r win-x64 --self-contained `
    -p:ContinuousIntegrationBuild=true -o (Join-Path $staging 'app') -nologo
if ($LASTEXITCODE -ne 0) { throw 'dotnet publish başarısız.' }

foreach ($script in 'install.ps1', 'update.ps1', 'uninstall.ps1', 'grant-media-access.ps1', 'common.ps1') {
    Copy-Item (Join-Path $PSScriptRoot $script) $staging
}

$docs = Join-Path $staging 'docs'
New-Item -ItemType Directory -Path $docs | Out-Null
foreach ($doc in 'Installation.md', 'User-Guide.md', 'Configuration.md', 'Backup-Restore.md', 'Release-Notes.md', 'Third-Party-Licenses.md') {
    $source = Join-Path $repository "docs\$doc"
    if (Test-Path $source) { Copy-Item $source $docs }
}

Compress-Archive -Path (Join-Path $staging '*') -DestinationPath "$staging.zip"
Write-Host "Paket: $staging.zip" -ForegroundColor Green
