# ADR-0037: Veri kökü sihirbazda ve yönetim panelinde seçilir; seçim varsayılan kökteki location.json'da durur

- **Durum:** Kabul edildi · **Tarih:** 2026-12-07
- **Değiştirdiği karar:** P0 §5'teki "veri dizinleri sihirbazda gösterilir ama değiştirilmez" kararı (2026-11-29).

## Bağlam
Kullanıcı veri kökünü (veritabanı, ayarlar, önbellek, yedekler, loglar) arayüzden seçmek istiyor:
- varsayılan `C:\ProgramData\MediaManager` olarak kalmalı,
- başka bir klasör seçilebilmeli,
- daha önce kullanılan bir klasör yeniden seçilebilmeli.

Kök daha önce yalnızca yapılandırmadan (`MediaManager:Storage:DataRoot`: appsettings, ortam değişkeni, komut satırı) değiştirilebiliyordu.

Zorluk şu: veritabanı ve `appsettings.Local.json` kökün içinde. Bu yüzden seçilen kök bu ikisinde saklanamaz ve açılışta, veritabanı açılmadan önce bilinmesi gerekir.

## Karar
1. **Seçim dosyası.** Seçilen kök `{varsayılan kök}\location.json` dosyasında durur (geliştirmede `MediaManager-Dev` altında). Dosyada iki alan var:
   - `selected`: seçilen kök,
   - `history`: daha önce seçilen kökler, en fazla 10.

   Mutlak olmayan yollar ve ağ yolları okunmaz. Bozuk dosya yok sayılır ve varsayılan kök kullanılır. Yazma atomiktir. Varsayılan kök seçilirse `selected` kaldırılır.
2. **Öncelik sırası.** Yapılandırmada açıkça verilen kök → `location.json` → varsayılan kök. Yapılandırmada kök verildiyse arayüz kökü gösterir ama değiştirtmez. `reset-admin` aynı çözümlemeyi kullanır.
3. **Nerede seçilir.**
   - **Kurulum sihirbazının ilk adımında:** yalnızca sunucu bilgisayarından (loopback) ve kurulum tamamlanmamışken.
   - **Kurulumdan sonra:** yönetim panelinde (`/admin/storage` → "Veri klasörü"). Yalnızca SuperAdmin değiştirebilir ve "veriler taşınmaz, uygulama yeniden başlar" onayı gerekir. Değişiklik eski veritabanına audit kaydı (`settings.data_root.changed`) olarak yazılır.
4. **Veriler taşınmaz.** Seçim kaydedilir, bakım modu açılır ve uygulama yeniden başlar (ADR-0036'daki mekanizma). Yeni kök iki durumda olabilir:
   - Boşsa uygulama yeni kurulum olarak açılır ve sihirbaz gelir.
   - İçinde `Data\mediamanager.db` varsa uygulama o veriyle açılır.

   Eski kök diskte olduğu gibi kalır.
5. **Kabul edilen klasörler.**
   - Mutlak yol olmalı.
   - Ağ yolu olmamalı (SQLite ağ paylaşımında güvenilir değildir).
   - Kullanılan kökle aynı olmamalı.
   - Kütüphane klasörlerinin hiçbiriyle iç içe olmamalı.
   - Ya boş/var olmayan bir klasör ya da MediaManager verisi olan bir klasör olmalı. İçinde başka dosyalar olan klasör reddedilir, böylece veriler karışmaz.
   - Yazılabilir olmalı.
6. **İzinler.** Yeni veya boş bir klasörün devralması kapatılır. Yalnızca şu hesaplar erişir:
   - SYSTEM (tam denetim),
   - Administrators (tam denetim),
   - uygulamanın çalıştığı hesap (değiştirme).

   Bu, `Protect-DataRoot` ile aynı kuraldır (Risks S7). İzinler ayarlanamazsa seçim reddedilir. İçinde veri olan bir klasörün izinlerine dokunulmaz.
7. **Klasör gezgini.** Sunucunun sürücülerini (yerel disk ve çıkarılabilir; ağ sürücüleri hariç) ve alt klasörlerini listeler. Gizli ve sistem klasörleri gösterilmez, bir klasörde en fazla 500 alt klasör listelenir. JavaScript kullanmaz: her klasör `?folder=` sorgu parametreli bir bağlantıdır. Seçim, yol alanı olan bir formla yapılır. Gezgini yalnızca kökü değiştirebilecek kişiler görür (sihirbazda loopback, panelde SuperAdmin).
8. **İstemciden gelen yol.** "İstemci dosya yolu göndermez" kuralı (CLAUDE.md §5) medya, görsel ve altyazı erişimi içindir. Veri kökü, FFmpeg dizini ve kütüphane klasörü gibi bir yönetim ayarıdır. Yol sunucuda doğrulanır ve yalnızca yetkili kişiden kabul edilir.
9. **Kurulum betikleri.**
   - `install.ps1 -DataRoot` artık hizmetin ortam değişkeni yerine `location.json` yazar. Böylece kök sonradan panelden değiştirilebilir.
   - Varsayılan kök her durumda hazırlanır ve korunur, çünkü hizmet `location.json`'ı yazabilmelidir.
   - `update.ps1` ve `uninstall.ps1` önce eski kurulumların ortam değişkenine, sonra `location.json`'a bakar.
   - `uninstall.ps1 -RemoveData` seçili kökü ve `location.json`'ı siler. Daha önce kullanılan diğer köklere dokunmaz.

## Alternatifler
- **Yalnızca yapılandırma (önceki karar):** Arayüzden seçim yok; kullanıcı isteğini karşılamaz.
- **Seçimi uygulama klasöründe tutmak:** Güncellemede (`update.ps1`) uygulama klasörü değiştirilir ve `Program Files` hizmet hesabına yazılabilir değildir.
- **Seçimi Windows kayıt defterinde tutmak:** Geliştirme ortamında yönetici yetkisi ister ve betikler ile testler için daha karmaşıktır.
- **Verileri yeni köke taşımak:** Uzun süren, yarıda kalırsa tutarsızlık bırakan bir iş. Kullanıcı taşımasız seçimi seçti (2026-12-07).
- **Tarayıcıda metin kutusu ve liste (klasör gezgini olmadan):** Kullanıcı sunucu klasör gezginini seçti (2026-12-07).

## Sonuçlar
- Kök arayüzden seçilebilir; daha önce kullanılan kökler "Kurulu" etiketiyle listelenir.
- Varsayılan kökte açılışta oluşan boş veritabanı silinmez. Yanlış klasörde silme riskini almamak için bilerek böyle bırakıldı.
- Konsolda (`dotnet run`) yeniden başlama yeni bir pencerede olur (ADR-0036). Hizmette çıkış kodu 75 ile kurtarma ayarı yeniden başlatır.
- Seçilen kök sonraki açılışta erişilemezse (örneğin çıkarılmış USB disk) uygulama başlamaz ve hata loglanır. Sessizce başka bir köke geçmez.
