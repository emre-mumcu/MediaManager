# MediaManager — Güvenlik ve Performans Riskleri

- **Durum:** Onaylandı (Tur 3, 2026-11-29)
- **Tarih:** 2026-11-29
- **Kapsam:** P0 §21 Tur 3, madde 13–14. Her riskin önlemi, hangi fazda uygulanacağı ve nasıl doğrulanacağı belirtilmiştir. Doğrulama sütunundaki testler, ilgili fazın kabul kriterlerine dahildir ([Roadmap.md](Roadmap.md)).

Değerlendirme: **Etki** ve **Olasılık** Y (yüksek) / O (orta) / D (düşük).

---

## 1. Güvenlik riskleri

Tehdit modeli: Sunucu yalnızca ev içinde, güvenilen aile üyelerine açık. Gerçekçi tehditler şunlar:
- Yanlış yapılandırma sonucu internete açılma.
- Yerel ağdaki başka bir cihazın (ör. ele geçirilmiş bir IoT cihazı veya misafir) erişim denemesi.
- Çocuk hesabının kısıtları aşması.
- Veri kaybı.
- Hassas verinin (2FA anahtarı, yedek) sızması.

| ID | Risk | Etki | Olasılık | Önlem | Faz | Doğrulama |
|---|---|:-:|:-:|---|:-:|---|
| **S1** | **Yetkisiz medya erişimi (IDOR):** ID'si bilinen bir öğenin stream, görsel, altyazı veya HLS endpoint'inden erişimi olmayan kullanıcıya sunulması | Y | O | Bütün sorgular `AccessibleItems` ile başlar (ADR-0015). HLS segmentleri oturum sahibine bağlıdır | 5+ | Endpoint tarama testi: her endpoint "erişimsiz kullanıcı" ve "yaş sınırlı Child" ile çağrılır; listede olmayan endpoint testi düşürür |
| **S2** | **Çocuk kısıtının aşılması:** arama, öneri, "Bu Gün Geçmişte", koleksiyon, kişi sayfası veya thumbnail üzerinden kısıtlı içeriğin görünmesi | Y | O | S1 ile aynı merkezi filtre; ebeveyn filtresi `AccessibleItems` içindedir. Kişi ve koleksiyon sayfaları da öğe listelerini bu filtreden geçirir | 5, 6, 9 | Child senaryolu entegrasyon testleri; her yeni liste/şerit için test zorunlu |
| **S3** | **Path traversal / junction:** veritabanındaki göreli yol veya medya klasörü içindeki bir junction/symlink ile klasör dışına çıkılması (ör. `C:\Windows`) | Y | D | `SafePathResolver` (tam yol + kök altında mı kontrolü). Taramada `AttributesToSkip = ReparsePoint`, böylece junction'lar izlenmez. Stream açılırken çözülen son yol tekrar kontrol edilir | 3, 6 | `..`, mutlak yol, junction ve symlink içeren test klasörleriyle birim ve entegrasyon testleri |
| **S4** | **İnternete açılma:** modemde port yönlendirme veya UPnP, ya da yönlendirilebilir (global) IPv6 adresi üzerinden dışarıdan erişim | Y | D | (1) `LocalNetworkOnlyMiddleware`. (2) Güvenlik duvarı kuralı yalnızca Private profil ve **RemoteAddress = LocalSubnet**. (3) Uygulama UPnP kullanmaz. **IPv6 notu:** Evdeki cihazlar global IPv6 adresiyle bağlanabilir. Middleware, sunucunun kendi ağ arayüzleriyle **aynı IPv6 önekindeki** adresleri de yerel kabul eder | 2, 5, 11 | Middleware birim testleri (IPv4 özel/genel, IPv4-mapped IPv6, ULA, link-local, aynı önekli ve farklı önekli global IPv6). install.ps1 sonrası kural denetimi |
| **S5** | **Uygulamanın dışarıya istek göndermesi:** bir paketin telemetri veya güncelleme kontrolü yapması, CDN referansı kalması (ADR-0003 ihlali) | O | O | Paket seçiminde kontrol (ADR-0026). Render edilen HTML'de harici URL taraması. CSP yalnızca `self`. **Ek savunma (karar T2):** `MediaManager.Web.exe` ve `ffmpeg.exe`/`ffprobe.exe` için Windows Güvenlik Duvarı **giden bağlantı engelleme** kuralı | 4, 11 | Otomatik "harici kaynak yok" testi (render edilen sayfalarda `http(s)://` taraması). Phase 11'de ağ izleme ile dış bağlantı denetimi |
| **S6** | **Parola veya 2FA kaba kuvvet saldırısı** | O | D | Kilitleme (5 deneme / 15 dk), IP başına rate limit, 2FA kodu deneme sayacı (Identity), yaygın parola listesi, admin için 2FA zorunluluğu seçeneği | 5 | Entegrasyon testleri: kilitleme, rate limit 429, 2FA hatalı kod sayacı |
| **S7** | **2FA anahtarlarının veya yedeklerin sızması** | Y | D | ADR-0013 (şifreli anahtar, hash'li recovery code). Veri ve backup dizinlerinde kısıtlı ACL. Backup indirme yalnızca SuperAdmin'e açık ve yeniden kimlik doğrulama gerektirir | 5, 10 | Veritabanında düz metin anahtar olmadığını doğrulayan test. ACL'leri kontrol eden install testi |
| **S8** | **Yedeğin başka bir makinede açılamaması:** Data Protection anahtarları makine kapsamlı DPAPI ile korunduğu için **yeni bir bilgisayarda çözülemez**. Disk arızasında yedek geri yüklenirse 2FA anahtarları ve oturumlar kullanılamaz | O | O | **Karar T1:** Backup'a, kullanıcının belirlediği **yedek parolası** ile (PBKDF2 + AES-GCM) şifrelenmiş taşınabilir bir anahtar kopyası eklenir. Parola belirlenmemişse farklı makinede restore sonrası bütün kullanıcıların 2FA'sı sıfırlanır ve bu durum açıkça uyarılır | 10 | Farklı DPAPI kapsamını taklit eden restore testi (taşınabilir anahtarla çözme). Parolasız senaryoda 2FA sıfırlama akışı testi |
| **S9** | **XSS:** NFO, dosya adı, EXIF veya kullanıcı girdisinin HTML olarak render edilmesi | O | D | Blazor varsayılan olarak HTML-encode eder. Kullanıcı verisiyle `MarkupString` kullanımı yasaktır. CSP inline script'e izin vermez. Altyazı metni `textContent` ile işlenir | 4+ | Kötü niyetli içerikli (`<script>`, `onerror=`) NFO, dosya adı ve EXIF örnekleriyle render testleri |
| **S10** | **CSRF:** Cookie ile kimlik doğrulanan JS endpoint'lerine (ilerleme, favori) başka bir sitenin istek göndermesi | O | D | `SameSite=Strict`. Durum değiştiren API'ler ayrıca `X-MM-Request: 1` özel başlığını ister (cross-site formlar bu başlığı gönderemez). Blazor formlarında antiforgery | 5 | Başlıksız ve başka origin'den gelen istek testleri (403) |
| **S11** | **Kötü niyetli veya bozuk medya dosyası:** FFmpeg, Skia veya EXIF ayrıştırıcısında açık veya çökme | O | D | Bu dosyalar ayrı süreçte çalışır (FFmpeg) veya sınırlı bellekle işlenir (Skia: `SKCodec` ile küçültülmüş decode). FFprobe 30 sn, kare çıkarma 60 sn zaman aşımı. Servis hesabı düşük yetkili. FFmpeg sürümü health check'te gösterilir | 3, 6, 8 | Bozuk ve kesik dosya örnekleriyle testler: iş başarısız olur, sunucu ayakta kalır, ScanIssue kaydı oluşur |
| **S12** | **Yükleme saldırıları:** profil fotoğrafı, kapak görseli veya altyazı ile zararlı içerik ya da disk doldurma | O | D | Boyut sınırları (görsel 20 MB, altyazı 2 MB). Görseller Skia ile yeniden kodlanır (EXIF ve gömülü veri atılır). Altyazı metin olarak doğrulanır. Dosyalar `wwwroot` dışında, rastgele adla saklanır | 5, 6 | Sahte uzantılı, çok büyük ve bozuk dosya testleri |
| **S13** | **Davet kodunun ele geçirilmesi** | D | D | Kod tek kullanımlık, 7 gün geçerli, hash'li saklanır, admin iptal edebilir. Kod ile alınan rol önceden sınırlıdır | 5 | Süresi dolmuş, kullanılmış ve iptal edilmiş kod testleri |
| **S14** | **Hassas verinin loglanması** | O | O | Serilog'da parola, token, kod ve anahtar alanlarını maskeleyen bir destructuring politikası. Query string loglanmaz. Exception mesajları kullanıcı girdisini doğrudan içermez | 2, 5 | Giriş ve 2FA akışlarından sonra log dosyasında hassas değer taraması yapan test |
| **S15** | **Bağımlılık tedarik zinciri** | O | D | Central Package Management, `packages.lock.json` + `RestoreLockedMode` (CI ve release derlemesinde). Statik JS kütüphaneleri sabit sürümde depoya kopyalanır ve kaynak/sürüm bilgisi Third-Party-Licenses.md'de tutulur | 2 | Release derlemesinde locked restore |
| **S16** | **Veri kaybı:** başarısız migration, restore veya güncelleme | Y | D | Migration, güncelleme ve restore öncesinde otomatik yedek. Yedek doğrulama (`integrity_check`). update.ps1 geri dönüşü. Medya dosyalarına hiç yazılmaz | 2, 10, 11 | Migration öncesi yedek testi. Restore ve geri dönüş senaryo testleri |
| **S17** | **`reset-admin` kötüye kullanımı** | D | D | Yalnızca yerel yönetici yetkisiyle çalışır (yerel yöneticinin makinenin tamamında zaten yetkisi vardır). Audit kaydı yazılır ve sonraki ilk girişte bütün SuperAdmin'lere bildirim gösterilir | 5 | CLI testleri: yönetici olmayan → çıkış kodu 2 |
| **S18** | **Self-signed sertifika uyarılarına alışma** (kullanıcının uyarıyı alışkanlıkla geçmesi) | D | O | Sertifikanın cihazlara güvenilir olarak nasıl ekleneceğine dair adım adım rehber ve `.cer` indirme sayfası. Sertifika parmak izi Server Information sayfasında gösterilir | 5 | Belgelendirme kontrolü |
| **S19** | **Phase 2–4'te kimlik doğrulama olmaması** | O | D | Yalnızca `127.0.0.1` / `::1` dinlenir (ADR-0025) | 2–4 | Dinlenen adresleri doğrulayan başlangıç testi |

---

## 2. Performans riskleri

### 2.1 Hedefler (Phase 11'de ölçülür)

Hedef ölçek: 10.000 film, 50.000 bölüm, 100.000 fotoğraf, 10 kullanıcı, 2 eşzamanlı transcoding. Ölçüm makinesi: geliştirme bilgisayarı (Ryzen 9 8940HX, RTX 5070), sıcak cache, yerel ağ.

| Metrik | Hedef |
|---|---|
| Ana sayfa sunucu yanıtı (Static SSR) | p95 < 300 ms |
| Kütüphane sayfası (60 öğe) | p95 < 300 ms |
| Arama (yazarken) | p95 < 200 ms |
| Görsel yanıtı (cache'te) | p95 < 50 ms |
| Direct Play başlatma | < 2 sn |
| Transcode başlatma (NVENC, 1080p) | < 5 sn |
| Transcode içinde sarma | < 4 sn |
| Değişmemiş kütüphanenin yeniden taranması (165.000 dosya) | < 3 dk |
| 10 kullanıcı + 2 transcode altında sunucu belleği | < 1,5 GB |
| 2 eşzamanlı 4K→1080p NVENC transcode | Gerçek zamanın ≥ 2 katı hız |

### 2.2 Riskler

| ID | Risk | Etki | Olasılık | Önlem | Faz | Doğrulama |
|---|---|:-:|:-:|---|:-:|---|
| **P1** | **İlk tarama süresi:** 60.000 video için probe ve kare üretimi saatler sürebilir (tahmini probe ~40 dk, görsel üretimi 8–16 saat; USB HDD'de daha uzun) | O | Y | Aşamalı tarama: öğeler önce dosya adıyla hemen listelenir, probe ve görseller arka planda gelir. **İstek üzerine öncelik:** görseli eksik bir öğe görüntülendiğinde üretimi High önceliğe alınır, bu sırada yer tutucu gösterilir. İlerleme ve tahmini süre gösterilir. Sistem boştayken paralellik artırılabilir | 3, 6 | 1.000 dosyalık sentetik setle süre ölçümü ve hedef ölçeğe ekstrapolasyon |
| **P2** | **Tarama sırasında SQLite yazma kilidi çakışması:** tarama yazarken kullanıcı işlemleri yavaşlar | O | O | WAL, yazma kapısı, 500 kayıtlık kısa transaction'lar (ADR-0017). Web yazmaları küçük ve kapı dışında | 2, 6 | Yük testi: tarama sürerken ilerleme kaydı p95 < 100 ms |
| **P3** | **Yoğun görsel istekleri:** galeri ve ızgaralarda yüzlerce küçük istek | O | Y | HTTPS üzerinde HTTP/2 (Kestrel). `immutable` cache başlıkları ve versiyonlu URL'ler. `loading="lazy"`. Doğru boyutta WebP. Galeride sayfa sayfa yükleme | 4, 8 | 100.000 fotoğraflık sentetik galeride kaydırma ölçümü |
| **P4** | **Blazor Interactive Server bellek kullanımı:** her sekme için bir circuit | O | O | Varsayılan render modu Static SSR. Interaktif adalar küçük tutulur. Circuit süre ve sayı sınırları yapılandırılır | 4+ | 10 kullanıcı × 3 sekme bellek ölçümü |
| **P5** | **Transcoding CPU yükü** (özellikle 4K HEVC, yazılım encoder) | Y | O | NVENC öncelikli (ADR-0006). Eşzamanlılık sınırı. Kullanıcı bazlı izin ve bitrate. Mümkünse DirectStream tercih edilir. Arka plan işleri transcode sırasında paralelliği yarıya indirir | 7 | NVENC ve libx264 karşılaştırmalı hız ölçümü |
| **P6** | **HLS'de sarma gecikmesi** (FFmpeg yeniden başlatma) | O | O | Anahtar kare odaklı `-ss` (girdi tarafında). 6 sn segment. Yeniden başlatmada önceki segmentler korunur | 7 | Sarma süresi ölçümü |
| **P7** | **Uyuyan USB/HDD disklerin uyanma gecikmesi** (5–15 sn) ve sağlık kontrolünün diski sürekli uyanık tutması | O | Y | Sağlık kontrolü yalnızca kök dizin varlığına bakar (önbellekli meta veri), dosya okumaz. Oynatıcı uzun ilk yanıtı "disk hazırlanıyor" mesajıyla tolere eder. Periyodik tarama aralığı ayarlanabilir | 6, 7 | USB disk ile manuel test |
| **P8** | **Büyük fotoğraflarda bellek patlaması** (50 MP ve üzeri) | O | O | `SKCodec.GetScaledDimensions` ile decode sırasında küçültme. Fotoğraf worker paralelliği varsayılan 4 | 8 | 100 MP sentetik görselle bellek ölçümü |
| **P9** | **Görsel cache büyümesi** (tahmini 15–25 GB) | D | Y | Cache C: diskinde. Storage Management sayfasında kullanım görünür. Galeri önizlemeleri (`view.webp`) LRU ile sınırlandırılabilir (varsayılan sınırsız, ayarlanabilir). Yetim dosya temizliği | 8, 10 | Cache boyutu raporu |
| **P10** | **N+1 sorguları ve büyük sayfalar** | O | O | Projeksiyonlu sorgular (DTO'ya `Select`). Keyset pagination. Liste ekranlarında `UserItemData` tek join ile gelir. Geliştirmede EF sorgu logu | 3+ | Sorgu sayısı testi: liste sayfası başına en fazla 3 sorgu |
| **P11** | **Arama indeksinin güncelleme maliyeti** | D | D | İndeks artımlı güncellenir. Tam yeniden oluşturma yalnızca bakım işinde | 9 | 170.000 öğe ile yeniden oluşturma süresi < 2 dk |
| **P12** | **Hedef ölçekte test verisinin olmaması** | O | Y | `MediaManager.Testing` içinde veritabanını hedef ölçekte sentetik kayıtlarla dolduran bir seed aracı (dosya gerektirmez) | 6, 11 | Performans testleri bu veriyle çalışır |

---

## 3. Tur 3 karar noktaları (karara bağlandı, 2026-11-29)

| # | Soru | Karar |
|---|---|---|
| **T1** | Backup'a yedek parolasıyla şifrelenmiş taşınabilir anahtar kopyası eklenmesi (S8) | **Kabul.** Parolasız yedek de mümkün; başka bir makineye geri yüklenirse bütün kullanıcıların 2FA'sı sıfırlanır |
| **T2** | Giden bağlantı engelleme kuralı (S5) | **İsteğe bağlı, varsayılan kapalı.** install.ps1 kuralı yalnızca `-BlockOutbound` parametresi verilirse ekler. Asıl güvence, uygulamanın hiçbir dış bağımlılık ve dış bağlantı içermemesidir (ADR-0003); bu, "harici kaynak yok" testi ve Phase 11 ağ denetimiyle doğrulanır |
| **T3** | Performans hedefleri (§2.1) | **Kabul** |
