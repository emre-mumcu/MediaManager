# ADR-0035: Yedek biçimi ve yedek parolasıyla taşınabilir anahtar

- **Durum:** Kabul edildi · **Tarih:** 2026-12-06 (İB 10.4)

## Bağlam
P0 §14 bir yedeğin şunları kapsamasını istiyor: veritabanı, ayarlar, Data Protection anahtarları ve yüklenen görseller. Anahtarlar makine kapsamlı DPAPI ile korunduğu için başka bir bilgisayarda çözülemez (Risks.md S8). Karar T1 bu yüzden yedeğe, kullanıcının belirlediği yedek parolasıyla şifrelenmiş taşınabilir bir anahtar kopyası eklenmesini istiyor. Zamanlanmış yedekler kullanıcı yokken çalışır.

## Karar
- **Biçim:** Tek zip, adı `mm-backup-yyyyMMdd-HHmmss.zip`. İçeriği:
  - `manifest.json`: biçim, tarih, son migration, taşınabilir anahtar var mı.
  - `database.db`: `VACUUM INTO` anlık görüntüsü.
  - `appsettings.Local.json`.
  - `keys/`: bu makinenin DPAPI'siyle korunan anahtar dosyaları, aynen.
  - `uploads/`.
  - İsteğe bağlı `portable-key.json`.
  - Görsel cache'i ve medya yedeklenmez.
- **Yazma sırası:**
  - Anlık görüntü önce `integrity_check` ile denetlenir.
  - Zip geçici adla yazılır, sonra yeniden adlandırılır; yarım yedek kalmaz.
  - Bitmiş zip yeniden açılır, içindeki veritabanı `integrity_check` ile doğrulanır ve kayıt `Verified` olur.
- **Taşınabilir anahtar:**
  - İptal edilmemiş anahtarların çözülmüş tanımları `IKeyManager` ile dışa aktarılır (`<keys><key …><descriptor …/></key></keys>`).
  - Bu XML AES-256-GCM ile şifrelenir. Anahtar, yedek parolasından PBKDF2-SHA256 (600 000 tekrar, 16 bayt tuz) ile türetilir.
  - Dosya tuzu, tekrar sayısını, nonce'u ve etiketi taşır.
- **Parola saklama:**
  - Parola saklanmaz.
  - Paroladan türetilen anahtar Data Protection ile korunur (amaç `MediaManager.Backup.PortableKey.v1`) ve `Data\backup-key.json` dosyasına yazılır. Zamanlanmış yedekler de taşınabilir anahtarı bu sayede üretir.
  - Parola en az 12 karakterdir. Değiştirmek yeni tuz üretir.
- **Çalıştırma:**
  - Manuel ve zamanlanmış yedek `JobKind.Backup` arka plan işidir. İsteyen kullanıcı varsa iş manuel, yoksa zamanlanmış yedektir.
  - `ScanScheduler`, son yedek işinden `IntervalHours` geçince işi kuyruğa alır.
  - Ayarlar (`MediaManager:Backup`: dizin, son N, aralık) ADR-0034 mekanizmasıyla kaydedilir.
- **Saklama:** Başarılı yedeklerden yalnızca en yeni N tanesi tutulur. Silme yalnızca uygulamanın ürettiği `mm-backup-*.zip` adlarına uygulanır.
- **Yedek dizini:** Tam yol olmalıdır. Bir kütüphane klasörünün içinde veya üstünde olamaz.

## Alternatifler
- **Parolayı her yedekte sormak:** Zamanlanmış yedeklerde taşınabilir anahtar olmazdı.
- **Anahtarları düz XML olarak yedeğe koymak:** Yedeği ele geçiren herkes 2FA sırlarını çözerdi.
- **Yalnızca veritabanını yedeklemek:** P0 kapsamını karşılamaz.

## Sonuçlar
- Restore (İB 10.5) aynı makinede `keys/` dosyalarını kullanır.
- Başka bir makinede restore yedek parolasını ister. Taşınabilir anahtarlar yerel DPAPI ile yeniden korunur.
- Parola yoksa ya da bilinmiyorsa bütün kullanıcıların 2FA'sı sıfırlanır.
- Migration öncesi alınan yedekler (`mm-premigration-*.db`) eskisi gibi yalnızca veritabanıdır ve `BackupRecord` kaydı üretmez.
