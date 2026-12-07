# Kurulum ve İşletim

> Bu belge sunucuyu kuran ve işleten kişi içindir. Kurulum, güncelleme ve kaldırma, cihazlardan bağlanma ve yönetici hesabı
> kurtarma adımlarını anlatır. Kurulum betikleri internete bağlanmaz.

## Gereksinimler

- Windows 11 (64 bit). .NET kurmanız gerekmez; uygulama kendi çalışma zamanıyla gelir.
- Yönetici yetkisi olan bir Windows hesabı.
- Video dönüştürme ve kapak karesi için FFmpeg (ör. `C:\FFmpeg\bin`). Uygulama FFmpeg'i indirmez. FFmpeg olmadan doğrudan oynatma ve
  fotoğraf galerisi çalışır.
- Ev ağı Windows'ta **Özel ağ** olarak işaretli olmalıdır. Ortak ağda diğer cihazlar bağlanamaz.

## Kurulum

1. `MediaManager-<sürüm>-win-x64.zip` dosyasını bir klasöre açın (ör. `C:\Kurulum\MediaManager`).
2. PowerShell'i **Yönetici olarak çalıştır** ile açın ve o klasöre geçin.
3. Betikler indirilmiş bir arşivden geldiyse önce engeli kaldırın:

   ```powershell
   Get-ChildItem -Recurse | Unblock-File
   ```

4. Kurun. Medya klasörlerini ve FFmpeg klasörünü verin:

   ```powershell
   powershell -ExecutionPolicy Bypass -File .\install.ps1 -MediaFolder 'D:\Filmler', 'E:\Fotoğraflar' -FfmpegDirectory 'C:\FFmpeg\bin'
   ```

5. Betik sonunda yazan adresi tarayıcıda açın ve kurulum sihirbazını tamamlayın.

`install.ps1` şunları yapar:

| Adım | Ayrıntı |
|---|---|
| Uygulama | `C:\Program Files\MediaManager` (`-InstallDirectory` ile değişir) |
| Hizmet | `MediaManager`, sanal hesap `NT SERVICE\MediaManager`, gecikmeli otomatik başlatma. Bilgisayar açıldığında kendiliğinden başlar |
| Kurtarma | Hizmet çökerse 5 sn, 10 sn, 60 sn sonra yeniden başlatılır. Geri yükleme sonrası yeniden başlatma da bu ayarla çalışır |
| Veri dizini | `C:\ProgramData\MediaManager`. `-DataRoot` başka bir klasör verirse seçim `C:\ProgramData\MediaManager\location.json` dosyasına yazılır; sonradan **Yönetim → Depolama → Veri klasörü** ekranından değiştirilebilir (ADR-0037). Yalnızca SYSTEM, Administrators ve hizmet hesabı erişir |
| Medya klasörleri | Hizmet hesabına yalnızca **okuma** izni. Uygulama medya klasörlerine hiçbir şey yazmaz |
| Güvenlik duvarı | Uygulamaya gelen bağlantılar yalnızca **Özel** ağ profilinde ve **yerel alt ağdan** kabul edilir |
| Giden bağlantı engeli | İsteğe bağlı: `-BlockOutbound` verilirse uygulama, `ffmpeg.exe` ve `ffprobe.exe` için internete giden bağlantılar engellenir. Uygulama zaten dışarıya bağlanmaz; bu ek bir güvencedir |

### Sonradan medya klasörü eklemek

Hizmet yalnızca izin verilen klasörleri okuyabilir. Kütüphaneye yeni bir klasör eklemeden önce izin verin:

```powershell
powershell -ExecutionPolicy Bypass -File .\grant-media-access.ps1 -Path 'F:\Diziler'
```

NTFS olmayan USB disklerde (exFAT, FAT32) izin gerekmez. USB disk geç takılırsa veya çıkarılırsa kütüphane "erişilemiyor"
durumuna geçer; disk takılınca bir sonraki taramada yeniden çevrimiçi olur. Kayıtlar silinmez.

## Güncelleme

1. Yeni sürümün zip dosyasını ayrı bir klasöre açın.
2. Yönetici PowerShell'de o klasörden çalıştırın:

   ```powershell
   powershell -ExecutionPolicy Bypass -File .\update.ps1
   ```

`update.ps1` hizmeti durdurur, mevcut sürümü `C:\Program Files\MediaManager.previous` klasörüne saklar, yeni dosyaları koyar ve hizmeti
başlatır. Veritabanı şeması değişiyorsa uygulama önce `Backups\mm-premigration-*.db` yedeğini alır.

Yeni sürüm 3 dakika içinde başlamazsa betik **önceki sürüme döner**:

1. Önceki uygulama dosyalarını geri koyar.
2. Bu güncellemede alınmış migration öncesi yedeği veritabanının yerine koyar. Başarısız veritabanı `database.db.failed-update` olarak saklanır.
3. Eski sürümü başlatır.

Ayarlar, kullanıcılar, izleme geçmişi ve önbellek korunur.

## Kaldırma

```powershell
powershell -ExecutionPolicy Bypass -File .\uninstall.ps1
```

Hizmet, uygulama dosyaları ve güvenlik duvarı kuralları kaldırılır. **Veri dizini korunur.** Yeniden kurulumda aynı kullanıcılar ve
kütüphanelerle devam edilir. Veriyi de silmek için `-RemoveData` verin; bu işlem onay ister ve geri alınamaz. Medya dosyalarına hiçbir
koşulda dokunulmaz.

## Hizmeti yönetme

- Durum, durdurma ve başlatma: **Hizmetler** (`services.msc`) → MediaManager, ya da `Get-Service MediaManager`, `Restart-Service MediaManager`.
- Loglar: `C:\ProgramData\MediaManager\Logs`. Yönetim panelindeki **Denetim kaydı** ekranından da indirilebilir.
- Port: sırasıyla 11977, 12977 … denenir. Seçilen port logda ve **Sunucu bilgisi** ekranında yazar.

## Kurulum denetim listesi

Sürüm öncesinde temiz bir Windows 11 kullanıcı oturumunda bir kez yapılır:

1. `install.ps1` hatasız biter. `Get-Service MediaManager` → Running. Başlangıç türü "Otomatik (Gecikmeli Başlangıç)".
2. Telefondan `https://<bilgisayar adı>:11977` açılır.
3. `Get-NetFirewallRule -Group MediaManager` → yalnızca Private profil, RemoteAddress LocalSubnet.
4. `icacls C:\ProgramData\MediaManager` → yalnızca SYSTEM, Administrators ve `NT SERVICE\MediaManager`.
5. Bilgisayar yeniden başlatılır → hizmet kendiliğinden açılır.
6. USB diskteki kütüphane, disk takılı değilken "erişilemiyor" görünür. Disk takılınca tarama sonrası çevrimiçi olur.
7. Yedekleme ekranından bir yedek geri yüklenir → hizmet kendiliğinden yeniden başlar (çıkış kodu 75 ve kurtarma ayarı).
8. `update.ps1` aynı paketle çalıştırılır → hizmet yeniden açılır. Geri dönüşü denemek için paket klasöründeki `app\appsettings.json`
   bozulur (ör. son satır silinir) ve `update.ps1` yeniden çalıştırılır → önceki sürüme döner.
9. `uninstall.ps1` → hizmet ve kurallar gider, `C:\ProgramData\MediaManager` kalır.

## Cihazlardan bağlanma ve sertifika

Sunucuya yalnızca HTTPS ile bağlanılır: `https://<sunucu adı veya IP>:11977`. Port doluysa sunucu 12977, 13977 … sırasıyla
boş bir porta geçer; seçilen port başlangıç logunda yazar.

Sunucu ilk açılışta kendi **yerel kök sertifikasını** üretir. Bir cihaz bu sertifikaya bir kez güvendiğinde sunucuya
uyarısız bağlanır. Sunucu sertifikası süresi dolunca, IP adresi veya bilgisayar adı değişince kendiliğinden yenilenir;
cihazlarda yeniden işlem gerekmez.

Sertifikaya güvenmeden önce tarayıcı bir uyarı gösterir. Bu uyarıyı yalnızca **kendi ev ağınızdaki** sunucu için ve
sertifikayı aşağıdaki adımlarla ekleyene kadar geçin.

### Sertifikayı indirme

Cihazın tarayıcısında `https://<sunucu>:11977/certificate` adresini açın. Uyarıyı bir kez geçin; `…-ca.cer` dosyası iner.
Sunucu bilgisayarında aynı dosya `C:\ProgramData\MediaManager\Data\cert\ca.cer` konumundadır.

### Windows

1. `ca.cer` dosyasına çift tıklayın → **Sertifika Yükle** → **Geçerli Kullanıcı**.
2. **Tüm sertifikaları aşağıdaki depolama alanına yerleştir** → **Güvenilen Kök Sertifika Yetkilileri** → **Son**.
3. Tarayıcıyı yeniden başlatın.

### Android

1. **Ayarlar → Güvenlik → Şifreleme ve kimlik bilgileri → Sertifika yükle → CA sertifikası** (menü adları üreticiye göre
   değişebilir).
2. İndirilen `ca.cer` dosyasını seçin.

### iPhone ve iPad

1. Safari ile `/certificate` adresini açın ve profili indirin.
2. **Ayarlar → Genel → VPN ve Aygıt Yönetimi** altında profili yükleyin.
3. **Ayarlar → Genel → Hakkında → Sertifika Güven Ayarları** altında MediaManager kök sertifikası için tam güveni açın.

### Güvenlik notları

- Kök sertifikanın özel anahtarı yalnızca sunucuda, şifreli olarak durur; indirilen dosya yalnızca açık anahtardır.
- Sertifika yalnızca bu sunucuyu tanıtmak için kullanılır. Yine de yalnızca kendi sunucunuzun sertifikasını ekleyin.
- Sunucu yalnızca bu bilgisayardan ve yerel ağdan gelen bağlantıları kabul eder; internetten gelen istekler reddedilir.

## Yönetici hesabı kurtarma

Bütün süper yönetici hesaplarına erişimi kaybettiyseniz (parola unutuldu, iki adımlı doğrulama için kullanılan telefon
kayboldu ve kurtarma kodları yok), hesabı **sunucu bilgisayarında** komut satırından kurtarabilirsiniz. Bu işlemin ağ
üzerinden yapılabilen bir karşılığı yoktur.

### Gereksinimler

- Komut, MediaManager'ın kurulu olduğu bilgisayarda çalıştırılır.
- Komut istemi **"Yönetici olarak çalıştır"** ile açılmalıdır. Aksi halde komut hiçbir şeyi değiştirmeden çıkış kodu
  `2` ile sonlanır.
- Sunucunun en az bir kez çalışmış ve ilk kurulumun tamamlanmış olması gerekir. Veritabanı yoksa veya sunucu henüz yeni
  sürüme güncellenmediyse (bekleyen migration varsa) komut hiçbir şeyi değiştirmez.
- Sunucu çalışırken de kullanılabilir; durdurmanız gerekmez.

### Kullanım

Süper yönetici hesaplarını listelemek için:

```
MediaManager.Web.exe reset-admin --list
```

Bir hesabı kurtarmak için:

```
MediaManager.Web.exe reset-admin --user <kullanıcı adı>
```

Kullanıcı adında büyük/küçük harf farkı önemli değildir.

### Komutun yaptıkları

- 16 karakterlik **geçici bir parola** üretir ve ekrana yazar. Bu parola hiçbir yerde saklanmaz veya loglanmaz; ekrandan
  not alın. İlk girişte yeni bir parola belirlemeniz istenir.
- Hesabın **iki adımlı doğrulamasını kapatır**: authenticator anahtarı ve kurtarma kodları silinir. Girişten sonra
  "İki adımlı doğrulama" sayfasından yeniden kurabilirsiniz.
- Hesap kilidini kaldırır.
- Hesabın **bütün oturumlarını kapatır**. Çalışan sunucuda açık bir oturum varsa en geç 1 dakika içinde düşer.
- İşlemi denetim kaydına "komut satırı" olarak yazar.

Komut yalnızca **süper yönetici** hesaplarını kurtarır. Diğer kullanıcıların parolasını veya iki adımlı doğrulamasını,
giriş yapabilen bir yönetici "Kullanıcılar" sayfasından sıfırlar.

### Çıkış kodları

| Kod | Anlamı |
|---|---|
| 0 | İşlem başarılı (veya liste yazıldı) |
| 1 | Hatalı kullanım, kullanıcı bulunamadı, kullanıcı süper yönetici değil ya da veritabanı hazır değil |
| 2 | Komut istemi yönetici olarak çalıştırılmadı |

### Veri dizini farklıysa

Sunucu varsayılan veri dizini (`C:\ProgramData\MediaManager`) dışında bir dizin kullanıyorsa komut onu kendisi bulur: uygulama gibi
önce yapılandırmaya (`appsettings.json`, ortam değişkenleri), sonra arayüzde seçilen klasörün yazıldığı `location.json` dosyasına bakar.
Gerekirse dizini komutta belirtebilirsiniz:

```
MediaManager.Web.exe reset-admin --user <kullanıcı adı> --MediaManager:Storage:DataRoot=D:\MediaManagerVeri
```
