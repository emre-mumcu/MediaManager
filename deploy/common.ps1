# install.ps1, update.ps1, uninstall.ps1 ve grant-media-access.ps1 için ortak yardımcılar (İB 11.4). Doğrudan çalıştırılmaz.
# Hiçbir komut internete bağlanmaz.

$ExecutableName = 'MediaManager.Web.exe'
$DatabaseFileName = 'database.db'
$PreMigrationPrefix = 'mm-premigration-'

function Write-Step([string] $Message) {
    Write-Host "==> $Message" -ForegroundColor Cyan
}

function Invoke-Sc {
    & sc.exe @args | Out-Null
    if ($LASTEXITCODE -ne 0) { throw "sc.exe $($args -join ' ') başarısız (kod $LASTEXITCODE)" }
}

# Klasörü eşler (robocopy /MIR). Robocopy 8 ve üstü kodlarda hata verir.
function Copy-AppFiles([string] $From, [string] $To) {
    New-Item -ItemType Directory -Force -Path $To | Out-Null
    & robocopy.exe $From $To /MIR /R:3 /W:2 /NFL /NDL /NJH /NJS /NP | Out-Null
    if ($LASTEXITCODE -ge 8) { throw "Dosyalar kopyalanamadı: $From -> $To (robocopy kodu $LASTEXITCODE)" }
}

# Çökmede ve sıfır olmayan çıkış kodunda (geri yükleme sonrası 75) yeniden başlatır; sayaç günde bir sıfırlanır.
function Set-RecoveryActions([string] $ServiceName) {
    Invoke-Sc failure $ServiceName 'reset=' 86400 'actions=' 'restart/5000/restart/10000/restart/60000'
    Invoke-Sc failureflag $ServiceName 1
}

# Varsayılan veri kökü; seçim dosyası (location.json, ADR-0037) her zaman buradadır.
function Get-DefaultDataRoot { return Join-Path $env:ProgramData 'MediaManager' }

function Get-LocationFile { return Join-Path (Get-DefaultDataRoot) 'location.json' }

# Hizmetin veri kökü (uygulamayla aynı sıra): eski kurulumların hizmet ortam değişkeni → location.json'da seçilen kök → varsayılan kök.
function Get-DataRoot([string] $ServiceName) {
    $environment = (Get-ItemProperty -Path "HKLM:\SYSTEM\CurrentControlSet\Services\$ServiceName" -Name Environment -ErrorAction SilentlyContinue).Environment
    $entry = $environment | Where-Object { $_ -like 'MediaManager__Storage__DataRoot=*' } | Select-Object -First 1
    if ($entry) { return $entry.Substring($entry.IndexOf('=') + 1) }
    $locationFile = Get-LocationFile
    if (Test-Path $locationFile) {
        $selected = (Get-Content -Raw -Encoding UTF8 $locationFile | ConvertFrom-Json).selected
        if ($selected) { return $selected }
    }
    return Get-DefaultDataRoot
}

# Kurulumda farklı bir veri kökü verildiyse location.json'a yazılır; kök sonradan yönetim panelinden de değiştirilebilir.
function Set-DataRootSelection([string] $DataRoot) {
    $json = ConvertTo-Json -InputObject ([ordered]@{ selected = $DataRoot; history = @($DataRoot) })
    [System.IO.File]::WriteAllText((Get-LocationFile), $json, (New-Object System.Text.UTF8Encoding $false))
}

function Get-InstallDirectory([string] $ServiceName) {
    $service = Get-CimInstance Win32_Service -Filter "Name='$ServiceName'"
    if (-not $service) { throw "'$ServiceName' hizmeti kurulu değil." }
    return Split-Path ($service.PathName.Trim('"'))
}

# Veri dizini: devralma kapatılır; yalnızca SYSTEM, Administrators (tam) ve hizmet hesabı (değiştirme) erişir (Risks S7).
function Protect-DataRoot([string] $Path, [string] $ServiceName) {
    & icacls.exe $Path /inheritance:r /grant:r '*S-1-5-18:(OI)(CI)F' '*S-1-5-32-544:(OI)(CI)F' "NT SERVICE\${ServiceName}:(OI)(CI)M" /Q | Out-Null
    if ($LASTEXITCODE -ne 0) { throw "Veri dizini izinleri ayarlanamadı: $Path" }
}

# Medya ve FFmpeg klasörleri: hizmet hesabına yalnızca okuma. NTFS olmayan diskte (exFAT/FAT32 USB) izin gerekmez.
function Grant-ReadAccess([string] $Path, [string] $ServiceName) {
    if (-not (Test-Path $Path)) { Write-Warning "Klasör bulunamadı, atlandı: $Path"; return }
    & icacls.exe $Path /grant "NT SERVICE\${ServiceName}:(OI)(CI)RX" /Q | Out-Null
    if ($LASTEXITCODE -ne 0) { Write-Warning "Okuma izni verilemedi (NTFS olmayan disklerde gerekmez): $Path" }
    else { Write-Host "    okuma izni: $Path" }
}

function Set-FirewallRules([string] $Executable, [string] $ServiceName, [switch] $BlockOutbound, [string[]] $OutboundPrograms = @()) {
    Remove-FirewallRules -ServiceName $ServiceName
    New-NetFirewallRule -DisplayName "$ServiceName (yerel ağ)" -Group $ServiceName -Direction Inbound -Program $Executable `
        -Protocol TCP -Action Allow -Profile Private -RemoteAddress LocalSubnet | Out-Null
    if ($BlockOutbound) {
        foreach ($program in @($Executable) + $OutboundPrograms) {
            New-NetFirewallRule -DisplayName "$ServiceName (internete çıkış engeli) $(Split-Path $program -Leaf)" -Group $ServiceName `
                -Direction Outbound -Program $program -Action Block -RemoteAddress Internet | Out-Null
        }
    }
}

function Remove-FirewallRules([string] $ServiceName) {
    Get-NetFirewallRule -Group $ServiceName -ErrorAction SilentlyContinue | Remove-NetFirewallRule
}

function Test-OutboundBlocked([string] $ServiceName) {
    return [bool](Get-NetFirewallRule -Group $ServiceName -ErrorAction SilentlyContinue | Where-Object Direction -eq 'Outbound')
}

# Hizmet bir portu dinleyene kadar bekler; port numarasını döndürür. Hizmet durursa veya süre dolarsa $null.
function Wait-ForListening([string] $ServiceName, [int] $TimeoutSeconds) {
    $deadline = (Get-Date).AddSeconds($TimeoutSeconds)
    while ((Get-Date) -lt $deadline) {
        $service = Get-CimInstance Win32_Service -Filter "Name='$ServiceName'"
        if ($service.State -eq 'Stopped') { return $null }
        if ($service.ProcessId) {
            $listen = Get-NetTCPConnection -OwningProcess $service.ProcessId -State Listen -ErrorAction SilentlyContinue | Select-Object -First 1
            if ($listen) { return $listen.LocalPort }
        }
        Start-Sleep -Seconds 2
    }
    return $null
}

function Stop-ServiceAndWait([string] $ServiceName) {
    $service = Get-CimInstance Win32_Service -Filter "Name='$ServiceName'"
    if (-not $service -or $service.State -eq 'Stopped') { return }
    $processId = $service.ProcessId
    Stop-Service -Name $ServiceName -Force
    if ($processId) { Wait-Process -Id $processId -Timeout 60 -ErrorAction SilentlyContinue }
}

function Show-NetworkProfileWarning {
    $public = Get-NetConnectionProfile -ErrorAction SilentlyContinue | Where-Object NetworkCategory -eq 'Public'
    foreach ($network in $public) {
        Write-Warning "'$($network.Name)' ağı Ortak (Public) olarak işaretli. Diğer cihazların bağlanabilmesi için Ayarlar > Ağ ve İnternet bölümünden Özel ağ yapın."
    }
}
