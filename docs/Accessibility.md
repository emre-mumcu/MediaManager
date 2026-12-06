# Erişilebilirlik (WCAG 2.2 AA)

Bu belge v1.0'ın WCAG 2.2 AA hedefine karşı nasıl denetlendiğini kaydeder (İB 11.3). Geliştiriciler ve sürüm kararını veren kişi içindir. Denetim tarihi: 2026-12-06.

## Otomatik denetim

`tests/MediaManager.Web.Tests/Integration/AccessibilityAuditTests.cs` her test çalıştırmasında koşar.

**İşaretleme denetimi.** Sayfalar örnek veriyle (film, dizi, fotoğraf, kişi) çizilir: 35 oturum açılmış sayfa ve giriş sayfası. Her sayfada şunlar denetlenir:

| Kural | WCAG |
|---|---|
| `<html lang>` var | 3.1.1 |
| `<title>` boş değil | 2.4.2 |
| Tek `<h1>`, başlık düzeyi atlanmıyor (h2 → h4 yok) | 1.3.1 |
| Gezinme menüsü olan sayfada "İçeriğe atla" bağlantısı ve `<main>` bölgesi var | 2.4.1 |
| Her `<img>` için `alt` var (süs görselinde boş) | 1.1.1 |
| Her form alanı etiketli (`<label for>`, içinde label, `aria-label`, `aria-labelledby` veya `title`) | 1.3.1, 4.1.2 |
| Her düğme ve bağlantının adı var (metin, `aria-label` veya alt metinli görsel) | 2.4.4, 4.1.2 |
| Pozitif `tabindex` yok | 2.4.3 |
| `id` değerleri tekil; `aria-labelledby` var olan bir `id`'ye işaret ediyor | 4.1.2 |

Denetim kurallarının kendisi de bilinen hatalı bir örnekle test edilir.

**Renk karşıtlığı (1.4.3, 1.4.11).** Tema belirteçlerinden (`Styles/_tokens.scss`) 22 renk çifti hesaplanır:

- Metin: en az 4,5:1. Koyu ve açık temada metin, ikincil metin, vurgu metni ve vurgu üzerindeki metin; her biri zemin ve yüzey renkleri üzerinde.
- Odak halkası: zeminde en az 4,5:1, yüzeyde en az 3:1.

Bir belirteç değiştirilip oran düşerse test başarısız olur.

### Denetimde düzeltilen

- Oynatıcıdaki "Girişi atla" düğmesinin metni yalnızca JavaScript ile yazılıyordu. Düğme gizliyken adsızdı. Artık sunucuda varsayılan metinle çizilir.
- Başka bir ihlal bulunmadı. Önceki fazlarda yapılanlar: atlama bağlantısı, `aria-current`, simgelerde `aria-hidden`, açık temada vurgu ve odak renklerinin AA'ya çekilmesi (Phase 4).

## Tasarımda karşılananlar

- **Klavye (2.1.1, 2.1.2):** Bütün işlevler bağlantı, düğme ve form alanlarıyla yapılır; özel tıklama alanı yok. Oynatıcıda Boşluk/K, ←/→, ↑/↓, M, F, C kısayolları var. Galeri görüntüleyicisinde ←/→ ve Esc kullanılır. Bootstrap modal ve menüleri odağı yönetir.
- **Odak görünürlüğü (2.4.7, 2.4.11):** `:focus-visible` için 2 px buz mavisi halka, 2 px boşlukla. Kartlarda odak, üzerine gelme ile aynı vurguyu açar.
- **Hareket (2.3.3):** `prefers-reduced-motion` açıkken geçiş ve kaydırma animasyonları kapanır.
- **Hedef boyutu (2.5.8):** Oynatıcı düğmeleri 2,6 rem (≈ 42 px). Diğer düğmeler Bootstrap boyutlarında, 24 px'in üstünde.
- **Dil (3.1.1, 3.1.2):** Sayfa dili seçili arayüz diline (TR, EN, DE) göre `lang` ile verilir.
- **Durum mesajları (4.1.3):** Form sonuçları `role="status"` / `role="alert"` ile, canlı iş ilerlemesi ve bildirimler `aria-live` ile duyurulur.
- **Kimlik doğrulama (3.3.8):** Girişte bilişsel test yok. Parola alanları yapıştırmaya ve parola yöneticisine açık (`autocomplete`).
- **Altyazı (1.2.2):** Video altyazıları (SRT, ASS, VTT, gömülü) oynatıcıda seçilebilir. Altyazının var olup olmaması içeriğe bağlıdır.

## Elle denetlenecekler

Aşağıdakiler tarayıcıda yapılır. Sonuçlar bu tabloya yazılır.

| Kontrol | WCAG | Nasıl | Sonuç |
|---|---|---|---|
| Yalnızca klavyeyle akış | 2.1.1, 2.4.3 | Giriş → ana sayfa → film → oynat → altyazı seç → geri; Tab sırası mantıklı, tuzak yok | Bekliyor |
| Odak her zaman görünür | 2.4.7, 2.4.11 | Aynı akışta odaklı öğe yapışkan başlık veya oynatıcı katmanının altında kalmıyor | Bekliyor |
| 320 px genişlik / %400 yakınlaştırma | 1.4.10 | Yatay kaydırma yalnızca poster şeritlerinde | Bekliyor |
| Metin aralığı | 1.4.12 | Satır aralığı 1.5 ve harf aralığı 0.12em uygulanınca içerik kesilmiyor | Bekliyor |
| Ekran okuyucu (NVDA) | 4.1.2 | Başlıklar, bölgeler, düğme adları ve oynatıcı durumu okunuyor | Bekliyor |
| Görsel karşıtlığı (kapak üstü metin) | 1.4.3 | Backdrop üstündeki başlık ve açıklama karartma katmanıyla okunuyor; açık ve koyu kapaklarla bakılır | Bekliyor |
| Lighthouse erişilebilirlik puanı | — | Ana sayfa, kütüphane, öğe, arama: ≥ 95 (Phase 4 kabul 6) | Bekliyor |
