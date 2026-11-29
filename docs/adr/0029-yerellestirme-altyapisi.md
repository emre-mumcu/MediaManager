# ADR-0029: Yerelleştirme altyapısı

- **Durum:** Kabul edildi · **Tarih:** 2026-11-29 · **İB:** 4.4

## Bağlam

P0 §8 ve CLAUDE.md §4 şunları ister:
- Arayüz Türkçe (varsayılan), İngilizce ve Almanca olmalıdır; sonradan dil eklenebilmelidir.
- Kullanıcıya görünen metinler kaynak dosyalarından gelmelidir.
- Tarih, sayı ve süre biçimleri kullanıcının diline göre gösterilmelidir.

Architecture §8.4 iki şeyi öngörür: özellik bazlı `.resx` dosyaları ve `IStringLocalizer<T>`, ve "kullanıcı tercihi → çerez → `tr-TR`" kültür sırası. Kullanıcı hesabı (`PreferredCulture`) Phase 5'te gelir.

Kullanıcı, kabuk (İB 4.2) ilk günden çok dilli yazılsın diye İB 4.4'ün İB 4.2'den önce yapılmasını onayladı (2026-11-29).

## Karar

1. **Kaynaklar:** `src/MediaManager.Web/Resources/` altında. Her özellik için bir işaret sınıfı (ör. `UiText`) ve aynı adda `.resx` dosyaları bulunur.
   - `ResourcesPath` kullanılmaz: gömülü kaynak adı, sınıfın tam adıyla aynıdır.
   - Bileşenler `IStringLocalizer<UiText>` gibi enjekte eder.
2. **Nötr kaynak dili Türkçedir** (`<NeutralLanguage>tr</NeutralLanguage>`).
   - `X.resx` Türkçedir; `X.en.resx` ve `X.de.resx` uydu derlemelere girer (`SatelliteResourceLanguages=tr;en;de`).
   - Bir çeviride eksik anahtar Türkçeye düşer.
3. **Desteklenen kültürler** `AppCultures` içindedir: `tr-TR` (varsayılan), `en-US`, `de-DE`. Yeni bir dil iki adımda eklenir: kaynak dosyaları ve bu listeye bir satır.
4. **Kültür sırası:** kullanıcı tercihi (İB 5.3'te sağlayıcı olarak eklenecek), sonra `.AspNetCore.Culture` çerezi, sonra `tr-TR`.
   - **`Accept-Language` ve sorgu dizesi sağlayıcıları kullanılmaz.** Kullanıcı seçmedikçe arayüz, tarayıcı dili ne olursa olsun Türkçedir.
   - Desteklenmeyen bir çerez değeri varsayılana düşer.
   - `Content-Language` başlığı ve `<html lang>` isteğin kültürünü yansıtır.
5. **Dil seçimi:** `POST /culture` (form: `culture`, `returnUrl`).
   - Form bağlayan bir Minimal API ucu olduğu için antiforgery doğrulaması otomatiktir. Desteklenmeyen kültür 400 döner.
   - Çerez bir yıl geçerlidir: HttpOnly, SameSite=Lax, gerekli (essential) çerez, HTTPS'te Secure.
   - `returnUrl` yalnızca uygulama içi yol olabilir: `/` ile başlar, `//` veya `/\` ile başlamaz, kontrol karakteri içermez. Aksi halde `/` adresine dönülür; açık yönlendirme yoktur.
   - Arayüz: `LanguagePicker` bileşeni, Bootstrap dropdown'ı içinde düz bir HTML formudur (ADR-0022). Diller kendi adlarıyla gösterilir ("Türkçe", "English", "Deutsch"); bu adlar `CultureInfo`'dan gelir ve çevrilmez.
6. **Biçimler:** `DisplayFormat` sınıfı boyut, süre ve tarih biçimlerini sağlar.
   - Boyut kültürün ondalık ayırıcısıyla yazılır; birim kısaltmaları (KB, MB, GB) bütün dillerde aynıdır.
   - Süre `h:mm:ss` biçimindedir, bütün dillerde aynıdır.
   - Tarih UTC'den sunucunun saat dilimine çevrilir ve kültürün kısa tarih + saat biçimiyle gösterilir.

## Alternatifler

- **Tarayıcı diline göre otomatik seçim (`Accept-Language`):** Reddedildi, çünkü P0 varsayılan dili Türkçe olarak belirler. Ev içi kullanımda dil bir kez seçilir ve hatırlanır.
- **Bileşen başına `.resx` (`Resources/Components/...`):** Reddedildi. Üç dilde dosya sayısı hızla artar; özellik bazlı gruplama Architecture §8.4 ile uyumludur.
- **İngilizce nötr dil:** Reddedildi. Varsayılan ve birincil dil Türkçedir; nötr dili Türkçe seçmek, Türkçe için uydu derleme aramasını gereksiz kılar.
- **Dil seçimi için sorgu dizesi (`?culture=`):** Reddedildi. GET ile durum değiştirmek doğru değildir ve bağlantılarda dil sızıntısına yol açar.

## Ek (İB 5.3a, 2026-11-30)
Kullanıcı tercihi ayrı bir kültür sağlayıcısı yerine girişte dil çerezine yazılarak uygulanır. Etkin sıra "kullanıcı tercihi → çerez → kurulumda seçilen sunucu varsayılanı → tr-TR" olur ve oturum açmamış sayfalar (giriş, kurulum) da aynı çerezle çalışır. Dil seçicinin tercihi hesaba kaydetmesi profil sayfasıyla birlikte gelir (Phase 6–10, "Me").

## Sonuçlar

- `ResourceFilesTests` her nötr `.resx` dosyası için şunları doğrular: her dilde çeviri dosyası vardır, anahtar kümeleri aynıdır, boş değer yoktur ve yetim çeviri dosyası yoktur. Ayrıca derlenmiş uydu kaynaklarının her kültürde okunabildiğini doğrular.
- İnteraktif (Interactive Server) bileşenler geldiğinde devre (circuit) kültürü ilk istekten alınır. Dil değişimi her zaman tam sayfa POST ve yönlendirme ile yapıldığından devre yeniden kurulur.
- Phase 3 iskelet sayfalarındaki sabit metinler (ADR-0027) İB 4.6'da kaldırılır. Bu sayfalardaki boyut, süre ve tarih gösterimi şimdiden `DisplayFormat` sınıfını kullanır.
