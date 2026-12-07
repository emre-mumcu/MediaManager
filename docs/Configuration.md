# Yapılandırma

Bu belge sunucuyu kuran ve yöneten kişi içindir. Hangi ayarın nerede durduğunu ve varsayılan değerini anlatır.

## Ayar kaynakları

Ayarlar aşağıdaki sırayla okunur. Sonraki kaynak öncekini ezer (Architecture §7, ADR-0034).

1. `appsettings.json` (uygulama klasörü): varsayılanlar.
2. `appsettings.{Ortam}.json`: `Development` ortamında geliştirme ayarları.
3. `Data\appsettings.Local.json` (veri dizini): bu makineye özgü ayarlar. Kurulum sihirbazı ve FFmpeg ekranı buraya yazar. Yedeğe dahildir.
4. Ortam değişkenleri (`MediaManager__Network__Port=12000` gibi).
5. Komut satırı (`--MediaManager:Network:Port=12000` gibi).
6. **Yönetim ekranında kaydedilen ayarlar** (`ServerSetting` tablosu). Bunlar en son uygulanır ve yeniden başlatmadan geçerli olur. Veritabanında oldukları için yedeğe dahildirler.

Veri kökü (`MediaManager:Storage:DataRoot`) `appsettings.Local.json` dosyasından okunmaz, çünkü o dosya bu kökün içindedir.

### Veri kökünü seçmek

Veri kökü genellikle arayüzden seçilir (ADR-0037):
- **Kurulum sihirbazının ilk adımında:** varsayılan klasör, sunucu klasör gezginiyle seçilen başka bir klasör ya da daha önce kullanılan bir klasör.
- **Kurulumdan sonra:** **Yönetim → Depolama → Veri klasörü** (yalnızca SuperAdmin).

Seçim `C:\ProgramData\MediaManager\location.json` dosyasına yazılır (geliştirmede `…\MediaManager-Dev\location.json`) ve uygulama yeniden başlar. Veriler taşınmaz:
- boş bir klasör yeni kurulum olarak açılır,
- içinde `Data\mediamanager.db` bulunan bir klasör o veriyle açılır,
- eski klasör diskte olduğu gibi kalır.

İçinde başka dosyalar bulunan klasör, ağ klasörü ve kütüphane klasörüyle iç içe olan klasör kabul edilmez. Yeni ya da boş bir klasörün erişimi SYSTEM, Administrators ve uygulamanın hesabıyla sınırlanır.

Kökün belirlenme sırası: yapılandırmada açıkça verilen `MediaManager:Storage:DataRoot` → `location.json` → varsayılan klasör. Yapılandırmada kök verildiyse arayüz onu yalnızca gösterir.

## Başlangıç ayarları

Bu ayarlar yalnızca açılışta okunur. Değiştirdikten sonra uygulamayı yeniden başlatın.

| Ayar | Varsayılan | Açıklama |
|---|---|---|
| `MediaManager:ProductName` | `MediaManager` | Arayüzde görünen ürün adı |
| `MediaManager:Storage:DataRoot` | `C:\ProgramData\MediaManager` (geliştirmede `…\MediaManager-Dev`) | Veri kökü: `Data`, `Cache`, `Uploads`, `Transcoding`, `Backups`, `Logs` |
| `MediaManager:Storage:CacheDirectory` | `{kök}\Cache` | Üretilen kapak, fotoğraf ve altyazı önbelleği |
| `MediaManager:Storage:TranscodingDirectory` | `{kök}\Transcoding` | Geçici HLS dosyaları; hızlı bir disk önerilir |
| `MediaManager:Storage:BackupDirectory` | `{kök}\Backups` | Varsayılan yedek dizini. Yönetim ekranındaki yedek dizini ayarı bunu ezer |
| `MediaManager:Network:Port` | boş: sırayla 11977, 12977, … 19977 | Sabit port |
| `MediaManager:Network:ListenOnLocalNetwork` | üretimde açık, geliştirmede kapalı | Yerel ağdan erişim. Kapalıyken yalnızca bu bilgisayardan erişilir |
| `MediaManager:FFmpeg:Directory` | boş: PATH | `ffmpeg.exe` ve `ffprobe.exe` klasörü (ör. `C:\FFmpeg\bin`). Sunucu bilgisi ekranından da ayarlanır |
| `MediaManager:Subtitles:FallbackEncoding` | `CP1254` | UTF-8 olmayan altyazılar için kodlama |
| `MediaManager:Streaming:SegmentSeconds` | 6 | HLS parça süresi |
| `MediaManager:Streaming:SessionTimeoutSeconds` | 60 | İstek gelmeyen yayının kapatılma süresi |
| `MediaManager:Scanning:WatcherDebounceSeconds` | 30 | Klasör değişikliğinden sonra taramanın başlaması için beklenen sessiz süre |
| `Serilog:MinimumLevel` | `Information` | Log ayrıntısı. Loglar `Logs\mm-yyyyMMdd.log` dosyalarına yazılır ve 30 gün tutulur |

## Yönetim ekranından değiştirilen ayarlar

Bu ayarlar **Yönetim paneli → Sunucu ayarları** (`/admin/settings`) ve **Yedekleme** (`/admin/backup`) ekranlarında değiştirilir. Aynı anahtarlar appsettings'e yazılırsa varsayılan olarak kullanılır, ama ekrandan kaydedilen değer onları ezer.

| Bölüm | Ayar | Varsayılan | Açıklama |
|---|---|---|---|
| `MediaManager:Playback` | `ResumeMinimumPercent` | 5 | Bu yüzdenin altında izlenen öğe "devam et" listesine girmez |
| | `CompletedPercent` | 90 | Bu yüzdeyi geçen öğe izlendi sayılır |
| `MediaManager:Streaming` | `MaxTranscodes` | 2 | Eşzamanlı dönüştürme sayısı |
| | `MaxSessions` | 6 | Eşzamanlı yayın sayısı |
| | `MaxSessionsPerUser` | 2 | Kullanıcı başına yayın sayısı |
| | `Encoder` | `auto` | `auto`, `nvenc` veya `libx264` |
| | `MinimumFreeDiskGigabytes` | 5 | Dönüştürme diskinde bırakılacak en az boş alan |
| `MediaManager:Artwork` | `FrameSeconds` | 60 | Kapak karesinin videodaki konumu (saniye) |
| `MediaManager:Scanning` | `MissingRetentionDays` | 30 | Kaybolan dosyanın kaydı silinmeden önce beklenen gün sayısı |
| | `BackgroundEnabled` | açık | Zamanlanmış tarama, bakım, yedek ve klasör izleme. Değişiklik yeniden başlatmada uygulanır |
| `MediaManager:Backup` | `Directory` | boş: varsayılan yedek dizini | Yedek dizini (ör. harici disk). Tam yol olmalı; kütüphane klasörü olamaz |
| | `KeepCount` | 7 | Saklanan yedek sayısı |
| | `IntervalHours` | 24 | Zamanlanmış yedek aralığı; 0 kapalı |

Kullanıcı bazlı ayarlar (dönüştürme izni, en yüksek bit hızı, yaş sınırı, kütüphane erişimi) **Kullanıcılar** ekranındadır. Yöneticilere 2FA zorunluluğu da oradadır.

## Gizli bilgiler

`appsettings.json` dosyasında parola veya anahtar tutulmaz. Sertifika, Data Protection anahtarları ve yedek parolasından türetilen anahtar veri dizininde, Windows DPAPI ile korunarak saklanır. Ayrıntılar [Security.md](Security.md) ve [Backup-Restore.md](Backup-Restore.md) belgelerindedir.
