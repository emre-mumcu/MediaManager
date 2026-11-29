# ADR-0028: "Gece Seansı" tasarım dili

- **Durum:** Kabul edildi · **Tarih:** 2026-11-29
- **Kaynak:** [docs/design/gece-seansi/](../design/gece-seansi/) (maket ve D1–D9 gerekçeleri)

## Bağlam
P0 §8 sıradan bir admin paneli değil, sinematik ve özgün bir arayüz ister. Architecture §8.1 "Gece Seansı" kimliğini önermişti; İB 4.0'da maketle somutlaştırıldı ve kullanıcı onayladı.

## Karar
| # | Karar |
|---|---|
| D1 | Koyu tema: zemin `#0B0E14`, yüzeyler `#121722` / `#1A2030`, kenarlık `#262E40`, metin `#EBE8E1`, ikincil `#98A1B3`, vurgu kehribar `#F2B544`, odak/bağlantı buz mavisi `#7FB4FF`. Açık tema: zemin `#F6F4EF`, yüzey `#FFFFFF`, vurgu `#C98A12` (metin olarak `#8F5F00`), odak `#2A62C0` (bkz. Ek) |
| D2 | Yazı tipi Inter (OFL), yerel; başlıklar 700–800, sıkı harf aralığı |
| D3 | Kart biçimi kütüphane türüne göre: film/dizi 2:3 poster; klip/kişisel video ve "Devam Et" 16:9; fotoğraf kare |
| D4 | Masaüstünde sol sidebar, mobilde 5 öğeli alt navigasyon (< 992 px) |
| D5 | Görsel alanları (hero, detay başlığı, oynatıcı) her temada koyu "sahne"; açık temada yuvarlak köşeli kart. Uygulama: sahne öğeleri `data-bs-theme="dark"` taşır, temaya duyarlı değerler yalnızca `--mm-*` değişkenlerinden okunur (İB 4.6) |
| D6 | Çevrimdışı içerik: gri tonlu görsel + rozet + açıklama |
| D7 | Oynatıcı: sağ panelde ses/altyazı/kalite, altyazı zaman kaydırma, "İntro'yu atla", "Sıradaki" |
| D8 | Yönetim aynı kabukta, kendi gezinmesiyle |
| D9 | İkonlar: Bootstrap Icons (yerel) |

Değerler yalnızca tema katmanında (`Styles/_tokens.scss`, `_bootstrap-overrides.scss`) tanımlıdır; marka değişikliği tek yerden yapılır (CLAUDE.md §6).

## Ek (İB 4.3, 2026-11-29): Açık temada WCAG 2.2 AA düzeltmesi

Onaylı açık tema değerlerinin dört kullanımı AA kontrast eşiğini (metin 4,5:1) karşılamıyordu. Tasarım niyeti korunarak düzeltildi; koyu tema değişmedi (bütün çiftleri AA'yı geçiyor).

| Kullanım | Önce | Sonra |
|---|---|---|
| Kehribar düğme (`#C98A12`) üzerindeki metin | beyaz, 2,95:1 | koyu mürekkep `#1B1406`, 6,2:1 |
| Kehribarın metin olarak kullanımı (outline düğme, etiket, etkin alt gezinme, marka ikonu) | `#C98A12` 2,7:1 / `#F2B544` 1,7:1 | yeni belirteç `--mm-accent-text` = `#8F5F00`, zeminde 5,0:1 |
| Bağlantı ve odak rengi | `#2F6FD6`, 4,4:1 | `#2A62C0`, 5,3:1 |

Sahne alanları (hero, detay başlığı, oynatıcı) her temada koyu kaldığından bu alanlarda parlak kehribar (`#F2B544`) kullanılmaya devam eder. Kural: kehribar dolgu (düğme, ilerleme çubuğu) `--mm-accent`, kehribar metin `--mm-accent-text` kullanır.

## Sonuçlar
- İB 4.1–4.6 bu dile göre yapılır; `mockup.css` taslağı Sass katmanına taşınır, maket klasörü tasarım referansı olarak kalır.
- Kart biçiminin kütüphane türüne bağlı olması, kütüphane listeleme bileşenlerinin türü bilmesini gerektirir.
