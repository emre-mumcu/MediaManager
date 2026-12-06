# Yedekleme ve geri yükleme

Bu belge sunucuyu yöneten kişi içindir. Yedeğin neyi kapsadığını, nasıl alınıp geri yüklendiğini ve başka bir bilgisayara taşımayı anlatır. Tasarım kararları ADR-0035 ve ADR-0036'dadır.

## Yedekte ne var

Her yedek, yedek dizininde tek bir dosyadır: `mm-backup-yyyyMMdd-HHmmss.zip`. İçeriği:

- Veritabanı: kullanıcılar, kütüphaneler, metadata, izleme geçmişi, ayarlar, audit kayıtları.
- `appsettings.Local.json`.
- Data Protection anahtarları: oturumları ve şifreli 2FA verisini çözen anahtarlar.
- Kullanıcıların yüklediği görseller (kapak, profil fotoğrafı).
- Yedek parolası belirlenmişse **taşınabilir anahtar**.

Yedekte olmayanlar:

- Medya dosyaları.
- Görsel ve altyazı önbelleği; bunlar yeniden üretilir.
- Geçici dönüştürme dosyaları.
- Loglar.
- Sunucu sertifikası; yeni makinede yeniden üretilir ve cihazlara yeniden tanıtılması gerekir.

> **Uyarı:** Yedek, 2FA verisini çözen anahtarları içerir. Yedek dosyalarını güvenli bir yerde saklayın.

## Yedek almak

**Yönetim paneli → Yedekleme** (`/admin/backup`) ekranı SuperAdmin ve Admin içindir.

- **Şimdi yedekle:** Yedek arka planda alınır. İlerleme **İşler** ekranında görünür.
- **Zamanlanmış yedek:** Varsayılan olarak 24 saatte bir alınır. 0 girilirse kapanır.
- **Saklama:** Son N yedek tutulur (varsayılan 7). Daha eskileri silinir. Yalnızca uygulamanın ürettiği `mm-backup-*.zip` dosyaları silinir.
- **Yedek dizini:** Harici bir disk seçilebilir. Tam yol olmalıdır; kütüphane klasörlerinin içinde veya üstünde olamaz.
- **Doğrulama:** Her yedekte veritabanı `PRAGMA integrity_check` ile denetlenir. Geçmişte "Doğrulandı" olarak görünür.
- **Güncelleme öncesi:** Uygulama yeni bir sürümle açıldığında veritabanı şeması değişecekse, önce `Backups\mm-premigration-*.db` alınır. Bu yalnızca veritabanının kopyasıdır.

## Yedek parolası (başka bilgisayara taşıma)

Data Protection anahtarları bu bilgisayarın Windows DPAPI'siyle korunur. Başka bir bilgisayarda çözülemezler. Yedek parolası belirlenirse her yedeğe anahtarların parolayla şifrelenmiş bir kopyası eklenir. Şifreleme PBKDF2-SHA256 (600 000 tekrar) ve AES-256-GCM ile yapılır.

- Parola en az 12 karakterdir. Parolanın kendisi saklanmaz; **unutulursa kurtarılamaz**.
- Parola belirlendikten sonra alınan yedekler taşınabilir anahtar içerir. Geçmişte anahtar simgesiyle gösterilir.
- Parola yoksa ve yedek başka bir bilgisayara geri yüklenirse bütün kullanıcıların 2FA ayarı sıfırlanır. Kullanıcılar yeniden giriş yapıp 2FA'yı baştan kurar.

## Geri yüklemek

Geri yüklemeyi yalnızca **SuperAdmin** başlatabilir: **Yedekleme → Geri yükle**.

1. Yedek, yedek dizinindeki dosyalardan seçilir. Başka bilgisayardan getirilen yedeği önce bu dizine kopyalayın.
2. Yedek başka bir bilgisayarda alındıysa yedek parolasını girin. Parola yoksa "2FA sıfırlanmasını kabul ediyorum" kutusunu işaretleyin.
3. Uygulama yedeği doğrular. Bozuk, daha yeni bir sürümle alınmış ya da parolası yanlış yedek reddedilir.
4. Uygulama bakım moduna geçer. Bütün kullanıcılar bakım sayfasını görür.
5. Mevcut durumun yedeği otomatik alınır ("Geri yükleme öncesi").
6. Uygulama yeniden başlar ve dosyaları yerine koyar:
   - Konsoldan çalışıyorsa yeni bir pencere açılır.
   - Windows hizmeti olarak çalışıyorsa hizmet yeniden başlatılır.
7. Geri yükleme sonrası herkesin yeniden giriş yapması gerekebilir. Audit kaydında `backup.restored` görünür.

Medya dosyalarına hiçbir aşamada dokunulmaz. Geri yüklenen kütüphanelerin klasör yolları yeni bilgisayarda farklıysa, kütüphane ekranından klasörleri güncelleyip tarama başlatın.

## Bir şeyler ters giderse

- Doğrulama veya hazırlık başarısız olursa bakım modu kapanır, uygulama çalışmaya devam eder ve hata ekranda gösterilir.
- Hazırlık yarım kalırsa (elektrik kesintisi gibi) bir sonraki açılışta hazırlık klasörü (`Data\restore\`) silinir ve mevcut veri korunur.
- Geri yüklemeden önce alınan yedek, yedek geçmişinde "Geri yükleme öncesi" olarak durur. Gerekirse aynı yolla ona dönülebilir.
- Yönetici parolası unutulduysa sunucu bilgisayarında `MediaManager.Web.exe reset-admin` komutunu kullanın ([Security.md](Security.md)).
