# ADR-0036: Geri yükleme hazırlanır ve uygulama yeniden başlarken uygulanır

- **Durum:** Kabul edildi · **Tarih:** 2026-12-06 (İB 10.5)

## Bağlam
P0 §14 ve Architecture §6.10 geri yükleme için şunları istiyor:
- bakım modu,
- işlerin durdurulması,
- önceden yedek,
- dosyaların değiştirilmesi,
- uygulamanın kendini yeniden başlatması.

Çalışan bir süreçte açık SQLite bağlantıları, Data Protection anahtar halkasının önbelleği ve yapılandırma sağlayıcıları dosyaları canlı değiştirmeyi kırılgan yapar. Başka makineye geri yüklemede anahtarlar yerel DPAPI ile çözülemez (S8, T1).

## Karar
1. **Doğrulama (istek içinde, kısa).** Yalnızca SuperAdmin başlatabilir.
   - Yedek, yedek dizininden adla seçilir (`mm-backup-yyyyMMdd-HHmmss.zip`); istemci yol göndermez.
   - Zip ve veritabanı doğrulanır.
   - Yedeğin son migration'ı bu sürümde bilinmiyorsa, yani yedek daha yeni bir sürümle alınmışsa, reddedilir.
   - Anahtar dosyaları bu makinenin DPAPI'siyle çözülmeye çalışılır.
   - Çözülemiyorsa iki yol vardır: yedek parolası taşınabilir anahtarı çözmelidir, ya da kullanıcı bütün 2FA'ların sıfırlanmasını açıkça onaylamalıdır.
2. **Hazırlık (arka planda, `RestoreCoordinator`; tek seferde bir tane).**
   - Bakım modu açılır: bütün istekler 503 alır ve kendini yenileyen bakım sayfasını görür.
   - Geri yükleme öncesi yedek alınır (`PreRestore`).
   - Yedek `Data\restore\` klasörüne çıkarılır (zip slip denetimiyle).
   - Anahtarlar seçilen yola göre hazırlanır:
     - Aynı makinede yedekteki dosyalar aynen alınır.
     - Taşınabilir anahtarla alınıyorsa `requiresEncryption` öğeleri yerel makine DPAPI'siyle yeniden şifrelenir ve Data Protection dosya biçiminde yazılır.
     - İkisi de yoksa anahtar alınmaz.
   - `restore.json` işareti en son yazılır.
   - Hata olursa bakım modu kapanır ve uygulama çalışmaya devam eder.
3. **Yeniden başlatma.**
   - Etkileşimli (konsol) çalışmada aynı komutla yeni bir süreç başlatılır. Yeni süreç `--mm-wait-for-pid=` argümanıyla eskisinin kapanmasını bekler.
   - Etkileşimsiz (hizmet) çalışmada süreç 75 çıkış koduyla kapanır; hizmetin kurtarma ayarı yeniden başlatır. install.ps1 bu ayarı Phase 11'de yapacak.
4. **Uygulama (açılışta, veritabanı ve Data Protection açılmadan önce).**
   - `RestoreFiles.ApplyDataFiles`: eski veritabanı silinir (`-wal` ve `-shm` dahil) ve hazırlanan veritabanı yerine konur. Ardından `appsettings.Local.json` değiştirilir ve anahtarlar **birleştirilir** (mevcut anahtarlar silinmez; yedek parolası dosyası okunabilir kalır).
   - İşaretsiz, yarım kalmış bir hazırlık silinir.
   - `ApplyUploads`: yüklenen görseller değiştirilir.
5. **Sonlandırma (migration'lardan sonra, `RestoreFinalizer`).**
   - Geri yükleme öncesi yedek, geri yüklenen veritabanına kaydedilir.
   - `backup.restored` audit kaydı yazılır.
   - Anahtar getirilemediyse bütün kullanıcıların 2FA'sı sıfırlanır.

## Alternatifler
- **Dosyaları çalışan süreçte değiştirmek:** Bağlantı havuzu, anahtar halkası ve yapılandırma önbellekleri yüzünden tutarsızlık riski taşır.
- **Ayrı bir yardımcı yürütülebilir dosya:** Dağıtıma ikinci bir program ekler.

## Sonuçlar
- Restore sırasında sunucu kısa bir süre yanıt vermez. Bakım sayfası kendini yeniler.
- Hizmet modunda yeniden başlatma, kurtarma ayarına bağlıdır.
- `reset-admin` aracı da aynı açılış adımını çalıştırır. Sonlandırma ise bir sonraki web açılışında yapılır.
