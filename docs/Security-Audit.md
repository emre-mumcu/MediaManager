# Güvenlik denetimi (İB 11.2)

Bu belge Risks.md §1'deki her güvenlik riskinin v1.0 öncesinde nasıl doğrulandığını kaydeder. Geliştiriciler ve sürüm kararını veren kişi içindir. Denetim tarihi: 2026-12-06.

Durum değerleri:

- **Doğrulandı:** Otomatik testlerle karşılanıyor.
- **Kısmen:** Bir parçası kurulum (İB 11.4) veya elle kontrol bekliyor.

| ID | Risk | Durum | Kanıt |
|---|---|---|---|
| S1 | Yetkisiz medya erişimi (IDOR) | Doğrulandı | `Security/AccessControlTests`: bütün uçlar erişimsiz kullanıcı ve yaş sınırlı Child ile çağrılır; listede olmayan uç testi düşürür. `MediaAccessTests`, `GalleryAccessTests`, `ImageEndpointTests` |
| S2 | Çocuk kısıtının aşılması | Doğrulandı | Arama, öneri, "Bu Gün Geçmişte", kişi ve koleksiyon listeleri aynı `AccessibleItems` filtresinden geçer; Child senaryolu entegrasyon testleri |
| S3 | Path traversal / junction | Doğrulandı | `ResolveFullPathTests` (`..`, mutlak yol), `LocalMediaFileSystemTests` (junction ve symlink izlenmez). İstemci dosya yolu göndermez; yedek dizini kütüphane klasörlerine karşı doğrulanır |
| S4 | İnternete açılma | Kısmen | `LocalNetworkOnlyMiddlewareTests`, `LocalNetworkPolicyTests` (IPv4 özel/genel, IPv4-mapped, ULA, link-local, aynı/farklı önekli IPv6). UPnP yok. Güvenlik duvarı kuralı (Private + LocalSubnet) İB 11.4'te `install.ps1` ile eklenir ve orada denetlenir |
| S5 | Uygulamanın dışarıya istek göndermesi | Doğrulandı | Aşağıdaki "Dış bağlantı denetimi" bölümü |
| S6 | Parola / 2FA kaba kuvvet | Doğrulandı | `AuthenticationTests` (kilitleme, 429 hız sınırı), `TwoFactorTests` (hatalı kod sayacı), `UserAccountsTests` |
| S7 | 2FA anahtarı veya yedeğin sızması | Kısmen | `IdentityStoreTests`: veritabanında düz metin 2FA anahtarı ve recovery code yok. Yedek ağ üzerinden indirilemez (indirme ucu yok); taşınabilir anahtar parolayla şifreli (`BackupArchiverTests`, `RestoreTests`). Veri ve yedek dizini ACL'leri İB 11.4'te `install.ps1` ile ayarlanır |
| S8 | Yedeğin başka makinede açılamaması | Doğrulandı | `RestoreTests`: farklı DPAPI kapsamı taklidiyle taşınabilir anahtarla çözme; parolasız senaryoda 2FA sıfırlama |
| S9 | XSS | Doğrulandı | `MediaPagesTests`, `SharedComponentTests`, `ShellTests`: `<script>` ve `onerror=` içeren başlık, NFO ve dosya adları kodlanarak gösterilir. Tek `MarkupString` kullanımı sunucuda QRCoder'ın ürettiği 2FA QR SVG'sidir; kullanıcı verisi içermez. CSP inline script'e izin vermez (`SecurityHeadersTests`) |
| S10 | CSRF | Doğrulandı | `SecurityHeadersTests`, `AccessControlTests`, `ProgressApiTests`, `PlaybackApiTests`: `X-MM-Request` başlığı olmayan durum değiştiren API istekleri 403 alır. Çerez `SameSite=Strict`, formlarda antiforgery |
| S11 | Kötü niyetli veya bozuk medya | Doğrulandı | `FfprobeClientTests`, `MediaProbeServiceTests`, `ScanPipelineTests`, `SkiaPhotoImagingTests`, `NfoParserTests`: bozuk dosya işi başarısız kılar, sunucu ayakta kalır, ScanIssue oluşur. **Yeni (İB 11.2):** FFmpeg ve ffprobe girdileri `-protocol_whitelist file` ile açılır (aşağıda) |
| S12 | Yükleme saldırıları | Doğrulandı | v1.0'daki tek yükleme kapak/arka plan görselidir: `ArtworkEditServiceTests` (20 MB sınırı, sahte uzantı, bozuk dosya; Skia ile yeniden kodlama, rastgele ad, `wwwroot` dışı). Profil fotoğrafı ve altyazı yükleme v1.0'da yok |
| S13 | Davet kodunun ele geçirilmesi | Doğrulandı | `InvitationTests`: süresi dolmuş, kullanılmış ve iptal edilmiş kod; hash'li saklama; deneme sınırı (429) |
| S14 | Hassas verinin loglanması | Doğrulandı | `SensitivePropertyMaskerTests`. **Yeni (İB 11.2):** `AuthenticationTests.Passwords_and_auth_cookies_do_not_reach_the_log_files`: başarılı ve başarısız girişten sonra log dosyalarında parola ve kimlik çerezi aranır |
| S15 | Bağımlılık tedarik zinciri | Doğrulandı | Central Package Management, dört üretim projesinde `packages.lock.json` (`OfflineDependencyTests`), CI/release derlemesinde `RestoreLockedMode`. Lisans ve sürüm listesi: [Third-Party-Licenses.md](Third-Party-Licenses.md) (14 paket ve 5 statik bileşen — Microsoft.Extensions.Hosting.WindowsServices İB 11.4 ile eklendi; denetimde `Directory.Packages.props` ile karşılaştırıldı, eksik yok) |
| S16 | Veri kaybı | Kısmen | `DatabaseMigratorTests` (migration öncesi yedek), `BackupArchiverTests` (`integrity_check`), `RestoreTests`, `RestoreServiceTests`. `update.ps1` geri dönüşü İB 11.4'te |
| S17 | `reset-admin` kötüye kullanımı | Doğrulandı | `AdminRecoveryCommandTests`: yerel yönetici olmayan kullanıcı → çıkış kodu 2; audit kaydı ve SuperAdmin bildirimi. Ağdan tetiklenen karşılığı yok |
| S18 | Self-signed sertifika uyarısına alışma | Doğrulandı | `.cer` indirme ve cihaza ekleme rehberi ([Security.md](Security.md)); parmak izi Sunucu bilgisi ekranında |
| S19 | Kimlik doğrulama öncesi dinleme | Doğrulandı | `StartupTests` dinlenen adresleri doğrular; `ListenOnLocalNetwork` kapalıyken yalnızca loopback dinlenir (çalışma zamanı denetiminde de görüldü) |

## Dış bağlantı denetimi (S5)

ADR-0003'e göre uygulama internete hiçbir istek göndermez. Bu şu katmanlarla doğrulanır:

1. **Paketler:** `OfflineDependencyTests` üretim projelerinin lock dosyalarında telemetri paketi (Application Insights, OpenTelemetry, Sentry, Seq vb.) olmadığını denetler.
2. **Kaynak kod (yeni):** `OfflineDependencyTests.Production_code_does_not_use_outbound_network_clients` `src/` altında `HttpClient`, `WebRequest`, `WebClient`, `TcpClient`, `UdpClient`, `ClientWebSocket`, `SmtpClient`, `AddHttpClient` ve `new Ping(` kullanımını yasaklar. `System.Net.Sockets` yalnızca yerel işlerde geçer: port denetimi, sertifika adresleri, yerel ağ politikası.
3. **Sayfalar:** `FrontendRulesTests` ve render testleri sayfalarda harici `http(s)://` kaynağı olmadığını denetler. CSP yalnızca `self` kaynaklara izin verir.
4. **FFmpeg (yeni):** Medya klasöründeki bir oynatma listesi (HLS, concat) veya uzantısı değiştirilmiş bir dosya, FFmpeg'e veya ffprobe'a HTTP isteği yaptırabilirdi. Bütün medya girdileri artık `-protocol_whitelist file` ile açılır (`FfmpegInput.LocalOnly`). Seçenek iç içe açılan parçalara da uygulanır. `OfflineDependencyTests.Ffmpeg_media_inputs_are_restricted_to_local_files` yeni bir `-i` girdisinin bu seçenek olmadan eklenmesini engeller.
5. **Çalışma zamanı:** 2026-12-06'da uygulama geliştirme ortamında 60 saniye çalıştırıldı (arka plan servisleri açık). `Get-NetTCPConnection` ve `Get-NetUDPEndpoint` ile denetlendi. Uygulama yalnızca `127.0.0.1:11977` ve `[::1]:11977` dinledi, dışarıya hiçbir bağlantı kurmadı. Bu denetim tarama, oynatma, dönüştürme ve yedekleme sırasında tekrarlanmalıdır. FFmpeg yeniden kurulduktan sonra kullanıcıyla yapılacak:

```powershell
$p = Get-Process MediaManager.Web
Get-NetTCPConnection -OwningProcess $p.Id | Where-Object { $_.State -ne 'Listen' -and $_.RemoteAddress -notmatch '^(127\.|::1|10\.|192\.168\.|172\.(1[6-9]|2\d|3[01])\.|fe80:|f[cd])' }
Get-Process ffmpeg, ffprobe -ErrorAction SilentlyContinue | ForEach-Object { Get-NetTCPConnection -OwningProcess $_.Id -ErrorAction SilentlyContinue }
```

Beklenen çıktı boştur. İsteğe bağlı giden bağlantı engelleme kuralı (karar T2) İB 11.4'te `install.ps1 -BlockOutbound` ile eklenir.

## Açık kalanlar

| Konu | Nerede kapanır |
|---|---|
| Güvenlik duvarı kuralı ve dizin ACL'leri (S4, S7) | İB 11.4 `install.ps1` |
| `update.ps1` geri dönüşü (S16) | İB 11.4 |
| Tarama, oynatma, dönüştürme ve yedekleme sırasında ağ izleme (S5) | FFmpeg kurulduktan sonra elle |
