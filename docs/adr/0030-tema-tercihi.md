# ADR-0030: Tema tercihi ve yanıp sönmeyen tema

- **Durum:** Kabul edildi · **Tarih:** 2026-11-29 · **İB:** 4.3

## Bağlam

P0 §8 "Tema" şunları ister:
- Koyu tema, açık tema ve sistem temasını takip etme.
- Kullanıcı tercihinin saklanması.
- Sayfa yüklenirken tema yanıp sönmemesi (flash). Varsayılan tema sinematik koyu temadır.

Kısıtlar:
- CSP yalnızca `self` kaynaklara izin verir, inline script yoktur (CLAUDE.md §2A).
- JavaScript yalnızca zorunlu istemci etkileşimleri için kullanılır (CLAUDE.md §6).
- Sayfalar Static SSR'dır ve Blazor enhanced navigation ile gezilir.
- Kullanıcı hesabı (Preferences) Phase 5'te gelir.

## Karar

1. **Tercih:** `dark` (varsayılan), `light` ya da `system`. Değer `mm.theme` çerezinde saklanır: HttpOnly, SameSite=Lax, bir yıl geçerli, HTTPS'te Secure. Geçersiz veya eksik değer koyu temaya düşer.
2. **Koyu ve açık tema sunucuda çizilir.** `App.razor`, `<html>` öğesine çerezden okunan `data-bs-theme` değerini yazar. İlk boyama doğru temayla yapılır; JavaScript gerekmez.
3. **Sistem modu:**
   - Sunucu `data-mm-theme="system"` ile birlikte `data-bs-theme="dark"` yazar.
   - `wwwroot/js/theme-init.js` `<head>` içinde, stil dosyalarından önce ve eşzamanlı (defer, async ya da module olmadan) yüklenir. Bu dosya harici olduğu için CSP ile uyumludur.
   - Betik `prefers-color-scheme` değerini ilk boyamadan önce uygular, işletim sistemi tercihi değişirse günceller ve `MutationObserver` ile değeri korur. Blazor enhanced navigation `<html>` özniteliklerini sunucudaki değere döndürse bile sistem teması kaybolmaz.
   - Betik yalnızca sistem modunda çalışır.
4. **Seçim:** `POST /theme` (form: `theme`, `returnUrl`). Dil seçimiyle aynı desen kullanılır (ADR-0029):
   - Antiforgery doğrulaması otomatiktir.
   - Bilinmeyen tema 400 döner.
   - Dönüş adresi yalnızca uygulama içi bir yol olabilir; ortak kod `PreferenceCookies`'tedir.
   - Arayüz: `ThemePicker` bileşeni, üst çubukta Bootstrap dropdown içinde bir formdur.
5. **Phase 5:** Oturum açmış kullanıcının tercihi hesabına (Preferences) yazılır ve çerezin önüne geçer. Çerez oturum açmamış istemci için kalır.

## Alternatifler

- **localStorage + head betiği (her mod için):** Reddedildi. Koyu ve açık tema JavaScript olmadan sunucuda doğru çizilebiliyor; betik yalnızca sunucunun bilemeyeceği sistem tercihi için gerekli.
- **Inline `<script>`:** Reddedildi; CSP `self` kuralına aykırıdır.
- **Anında, JavaScript ile tema değişimi (sayfa yenilemeden):** Gerek görülmedi. Tema seyrek değiştirilir; form gönderimi JavaScript olmadan da çalışır ve sunucuyla tek doğruluk kaynağı korunur.
- **`Sec-CH-Prefers-Color-Scheme` client hint:** Reddedildi. Tarayıcı desteği sınırlıdır ve ilk istekte gelmez.

## Sonuçlar

- `ThemeTests` şunları doğrular: çerez → `data-bs-theme`/`data-mm-theme` eşlemesi, betiğin `<head>` içinde ve eşzamanlı yüklenmesi, seçicinin yerelleştirilmesi, POST ucunun davranışı ve antiforgery.
- Gerçek tarayıcıda (headless Edge, DevTools protokolü) doğrulananlar:
  - Sistem modunda `data-bs-theme`, belge `interactive` durumuna geldiğinde zaten `light` (ilk boyamadan önce).
  - Enhanced navigation sonrasında değer korunuyor.
  - İşletim sistemi tercihi değişince tema anında güncelleniyor.
