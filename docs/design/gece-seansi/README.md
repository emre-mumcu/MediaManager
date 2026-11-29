# "Gece Seansı" tasarım maketi (İB 4.0)

- **Durum:** Onaylandı (2026-11-29) — ADR-0028
- **Tarih:** 2026-11-29
- **Açmak için:** Bu klasördeki `index.html` dosyasını tarayıcıda açın. Sağ alttaki çubukla ekranlar arasında ve açık/koyu tema arasında geçilir. Dar bir pencerede (≈ 390 px) mobil görünüm görülür.

Bu klasör yalnızca tasarım onayı içindir; uygulama tarafından kullanılmaz. Görseller telif nedeniyle gradyan yer tutuculardır. `mockup.css`, İB 4.1'de oluşturulacak Sass tema katmanının taslağıdır.

## Ekranlar

| Dosya | İçerik |
|---|---|
| `index.html` | Ana sayfa: sidebar, arama, hero (kaldığın yerden devam), "Devam Et" (16:9), "Son Eklenen Filmler" (2:3 poster, çevrimdışı örneği), "Klipler ve Kişisel Videolar" (16:9), "Bu Gün Geçmişte" (kare fotoğraflar) |
| `detail.html` | Film detayı: backdrop sahnesi, poster, kalite rozetleri, kalan süre, eylemler, açıklama, oyuncular, sürüm/ses/altyazı seçimi, teknik bilgi |
| `player.html` | Oynatıcı: üst bar, bölüm işaretli zaman çubuğu, kontroller, ses/altyazı/kalite paneli, altyazı zaman kaydırma, "İntro'yu atla" |
| `gallery.html` | Fotoğraf galerisi: zaman çizelgesi, yapışkan ay başlıkları, kare ızgara, video işareti |
| `admin.html` | Yönetim: istatistik kartları, medya kaynakları ve durumları, arka plan işleri, sunucu sağlığı |

## Önerilen tasarım kararları (onayınıza)

| # | Karar | Gerekçe |
|---|---|---|
| D1 | **Renk:** koyu zemin `#0B0E14`, yüzeyler `#121722` / `#1A2030`, vurgu **kehribar `#F2B544`**, odak/bağlantı **buz mavisi `#7FB4FF`**. Açık tema: `#F6F4EF` zemin, koyu kehribar `#C98A12` | Sinema salonu ışığı; Plex, Netflix ve Jellyfin renklerinden ayrışır. Vurgu yalnızca eylemlerde ve ilerlemede kullanılır |
| D2 | **Yazı tipi:** Inter (OFL), uygulamayla birlikte yerel; başlıklar 700–800, sıkı harf aralığı | Telefon/tablet gibi Segoe UI olmayan cihazlarda da aynı görünüm |
| D3 | **Kart biçimi kütüphane türüne göre:** Filmler ve diziler 2:3 poster; Klipler/kişisel videolar ve "Devam Et" 16:9; fotoğraflar kare | İB 3.3'teki gözlem: 2:3 merkez kırpma klip karelerinde fazla yakın kadraj üretiyor |
| D4 | **Gezinme:** masaüstünde sol sidebar (kütüphaneler dinamik), mobilde alt navigasyon (5 öğe) | Medya uygulamalarında alışılmış; tek elle kullanım |
| D5 | **Açık temada görsel alanları "koyu sahne" olarak kalır** (hero, detay başlığı, oynatıcı); sayfadan yuvarlak köşeli kart olarak ayrılır | Backdrop üzerindeki metnin her temada okunması |
| D6 | **Çevrimdışı içerik:** gri tonlu görsel + "Çevrimdışı" rozeti + açıklama | Kayıt silinmeden durumun anlaşılması (P0 §6) |
| D7 | **Oynatıcı:** sağdan açılan panelde ses, altyazı (zaman kaydırma dahil) ve kalite; "İntro'yu atla" ve "Sıradaki" düğmeleri | Phase 7 kapsamı; şimdiden yerleşim onayı |
| D8 | **Yönetim** aynı kabukta, kendi gezinmesiyle; daha yoğun tablolar ve durum noktaları | Tek tasarım dili |
| D9 | **İkonlar:** maketteki elle çizilmiş ikonlar yerine İB 4.1'de **Bootstrap Icons** (MIT, yerel) | CLAUDE.md §6 |

## Tema sınıfları (İB 4.1'de Sass'a taşınacak kısa liste)

`.mm-shell`, `.mm-sidebar`, `.mm-nav-link`, `.mm-topbar`, `.mm-bottom-nav`, `.mm-hero`, `.mm-detail-hero`, `.mm-backdrop`, `.mm-shelf`, `.mm-poster`, `.mm-thumb`, `.mm-art`, `.mm-progress` (`--mm-progress`), `.mm-badge-quality`, `.mm-chip`, `.mm-offline`, `.mm-player*`, `.mm-photo-grid`, `.mm-stat`, `.mm-status-dot`, `.btn-mm`, `.btn-glass`.

`style` özniteliği yalnızca çalışma zamanı değerleri için CSS değişkeni olarak kullanılır: `style="--mm-progress: 61%"`.
