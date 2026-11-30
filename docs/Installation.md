# Kurulum ve İşletim

> Bu belge sunucuyu kuran ve işleten kişi içindir. Kurulum paketi, Windows servisi ve güncelleme bölümleri Phase 11'de
> eklenecek; şu an HTTPS sertifikası ve yönetici hesabı kurtarma bölümleri vardır.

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
MediaManager.exe reset-admin --list
```

Bir hesabı kurtarmak için:

```
MediaManager.exe reset-admin --user <kullanıcı adı>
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

Sunucu varsayılan veri dizini (`C:\ProgramData\MediaManager`) dışında bir dizin kullanıyorsa, komut aynı yapılandırmayı
(`appsettings.json`) okur. Gerekirse dizini komutta belirtebilirsiniz:

```
MediaManager.exe reset-admin --user <kullanıcı adı> --MediaManager:Storage:DataRoot=D:\MediaManagerVeri
```
