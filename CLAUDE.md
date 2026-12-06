# MediaManager — Kalıcı Çalışma Kuralları

Bu dosya her oturumda geçerli olan kuralları içerir. Ürün gereksinimleri, kapsam ve faz planı [P0.md](P0.md) dosyasındadır; bir göreve başlamadan önce ilgili bölümünü oku.

Proje: Windows 11 üzerinde container olmadan çalışan, Jellyfin benzeri ama kendine özgü tasarımlı, **tamamen çevrimdışı** kişisel medya sunucusu ve fotoğraf galerisi. Yalnızca ev içi kullanım (localhost + yerel ağ). .NET 11, C# 15, ASP.NET Core 11, Blazor Web App, EF Core 11 + SQLite, ASP.NET Core Identity, **Bootstrap 5**.

---

## 0. Oturum başlangıcı ve süreklilik

- Her oturumun başında [docs/Status.md](docs/Status.md) dosyasını oku: güncel faz, tamamlanan işler, alınan kararlar, açık sorular ve sıradaki adım oradadır. Oturum kaybolsa veya silinse de çalışma bu dosyadan devam eder.
- Her iş biriminin, her turun ve her fazın sonunda `docs/Status.md` dosyasını güncelle.
- Benden gelen her yeni karar aynı iş birimi içinde kalıcı dokümanlara işlenir: kalıcı kural ise bu dosyaya, ürün gereksinimi ise P0.md'ye, mimari karar ise `docs/adr/` altına ve özet olarak `docs/Status.md`'ye. Kararlar yalnızca sohbette kalmaz.

---

## 1. Çalışma prensipleri

- Önce analiz et, sonra mimari oluştur, ardından kodla.
- **Ben onay vermeden kod üretimine geçme.** Bütün projeyi tek seferde kodlamaya çalışma; her aşamayı küçük, yönetilebilir görevlere böl.
- Belirsiz konularda sessizce varsayım yapma. Varsayımlarını açıkça listele; mimariyi, güvenliği veya veri modelini etkileyenler için onay iste.
- Teknik kararlarını gerekçelendir. Önemli kararları `docs/adr/` altında numaralı ADR olarak kaydet (bağlam, karar, alternatifler, sonuçlar).
- Bana sormadan harici uygulama yükleme; gerekiyorsa benden yüklememi iste.
- Bir göreve başlamadan önce ilgili mevcut dosyaları incele. Var olan çalışan kodu gereksiz yere yeniden yazma.
- Bir dosyayı değiştirirken mevcut kodun tamamını ve bağımlılıklarını dikkate al.
- Kod üretirken dosya yollarını açıkça belirt.
- Her aşamada derlenebilir ve test edilebilir bir proje bırak.
- Çalışmayan, eksik, mock veya placeholder kodu tamamlanmış gibi sunma. Tamamlanmamış özellikleri açıkça belirt.
- Her aşamanın sonunda build ve test sonuçlarını raporla. Bir sonraki aşamaya geçmeden önceki aşamanın tamamlandığını doğrula.
- Anlamlı her iş biriminin sonunda açıklayıcı bir Git commit mesajı öner; commit'i ben onayladıktan sonra yap.

### Kesin kurallara istisna prosedürü

Bu dosyadaki veya P0.md'deki "kesin" bir kural bir gereksinimi teknik olarak imkânsız kılıyorsa kuralı sessizce çiğneme, gereksinimi de sessizce düşürme. Çatışmayı, gerekçesini ve önerdiğin istisnayı yaz, onayımı bekle. Onaylanan istisnayı ADR olarak kaydet.

Onaylanmış istisnalar:
- Video oynatıcı için **hls.js** kullanılabilir.
- Gömülü video başlığı, dosya adı başlığının önüne yalnızca "temiz" görünüyorsa geçer (P0 §6 metadata sırası; ADR-0033).

---

## 2. Teknoloji ve paket kısıtları

- **Docker, Kubernetes veya herhangi bir container tabanlı çözüm kullanma.** Uygulama Windows 11 üzerinde doğrudan çalışır.
- UI modeli: **yalnızca Blazor Web App** (varsayılan Static SSR, gerektiği yerde Interactive Server). MVC View veya Razor Pages ile ikinci bir layout/yönlendirme sistemi kurma. API ve streaming için API Controller veya Minimal API.
- Kullanma: MediatR, AutoMapper, FluentAssertions v8+ (ticari lisans), Moq. Mock için NSubstitute; mapping manuel veya Mapperly.
- Yalnızca .NET 11 ile uyumlu, kararlı NuGet sürümleri. Eklenen her paketin lisansını kontrol et ve `docs/Third-Party-Licenses.md` dosyasına işle.
- Kullanılmayan paket, namespace, sınıf, metot ve bağımlılık bırakma.
- Frontend çatısı **Bootstrap 5** (5.3.x kararlı). Bootstrap 6 alpha aşamasında olduğu için kullanılmaz; ben açıkça istemeden Bootstrap 6'ya geçme (ADR-0002).
- FFmpeg uygulama ile birlikte dağıtılmaz ve internetten indirilmez; yolu yapılandırmadan okunur. Geliştirme makinesindeki kurulum: `D:\ffmpeg` (FFmpeg 9.0.2, kullanıcı PATH'inde; 2026-12-06).

---

## 2A. Çevrimdışı çalışma ve izolasyon (kesin kural)

Uygulama tamamen kapalı ve izole bir sistemdir (ADR-0003).

- **Çalışan uygulama internete hiçbir istek göndermez.** Harici API, metadata servisi (TMDB, TVDB, OMDb, OpenSubtitles vb.), CDN, web font, harita, telemetri, güncelleme kontrolü, QR servisi yok. Bu servisler için entegrasyon altyapısı veya "ileride eklenir" soyutlaması da kurulmaz.
- Metadata yalnızca yerel kaynaklardan gelir: kullanıcı düzenlemeleri, yerel NFO, gömülü etiketler, dosya adı/klasör yapısı, EXIF.
- Kapak ve arka plan görselleri internetten indirilmez; yerel görsellerden veya videonun kendisinden alınan kareden (varsayılan 1. dakika) üretilir.
- Bütün statik kaynaklar (Bootstrap, hls.js, ikonlar, fontlar) depoda/uygulamada yerel olarak bulunur. HTML'de harici URL'ye işaret eden `<link>`, `<script>`, `<img>` veya `@import` olamaz; CSP yalnızca `self` kaynaklara izin verir.
- Erişim yalnızca localhost ve yerel ağdandır; internetten erişim hiçbir koşulda desteklenmez. Özel ağ aralığı dışından gelen istekler reddedilir.
- E-posta/SMTP özellikleri yoktur.
- İstisna: Geliştirme sırasında NuGet paketlerinin indirilmesi. Bu yalnızca derleme zamanıdır; çalışan uygulamayı etkilemez.
- Eklenmek istenen bir paket çalışma zamanında ağ erişimi gerektiriyorsa (telemetri dahil) kullanılmaz veya bu özelliği kapatılır.

---

## 3. Mimari kurallar

- Katmanlar: `MediaManager.Domain`, `MediaManager.Application`, `MediaManager.Infrastructure`, `MediaManager.Web`. Modüller her projenin içinde özellik klasörleri olarak ayrılır. `src/` altında ayrı bir Shared/Common projesi oluşturma. Tek istisna: `tests/MediaManager.Testing` yalnızca test projelerinin referans verdiği test yardımcıları projesidir.
- Mimari ve veri modeli kaynakları: [docs/Architecture.md](docs/Architecture.md), [docs/Database-Design.md](docs/Database-Design.md), [docs/adr/](docs/adr/). Kod bunlarla çelişmemelidir; değişiklik gerekiyorsa önce dokümanı ve ilgili ADR'yi güncellemek için onay iste.
- Bağımlılık yönü kesindir: Domain hiçbir şeye bağımlı değildir (ASP.NET Core, EF Core, UI yok). Infrastructure ve Web, Application'daki sözleşmelere göre çalışır.
- Business logic Controller, endpoint veya Blazor bileşeni içinde bulunmaz. Blazor bileşenleri DbContext'i doğrudan kullanmaz; Application servisleri üzerinden çalışır.
- Generic Repository, kendi Unit of Work'ün veya gereksiz Service katmanları oluşturma. EF Core DbContext'i zaten Unit of Work'tür.
- Interface'i yalnızca gerçek bir soyutlama veya değiştirilebilirlik ihtiyacı olduğunda oluştur.
- Entity'leri UI veya API'ye doğrudan açma; DTO/ViewModel kullan.
- SQLite'a özgü kullanımlar (FTS5, PRAGMA'lar) Infrastructure katmanında izole edilir.
- Transcoding ve uzun süren işler HTTP isteği içinde değil, arka plan servislerinde çalışır.

---

## 4. Kod kuralları

- Nullable Reference Types açık; derleyici uyarıları hata olarak ele alınır.
- Gereken asenkron metotlarda `CancellationToken` desteği.
- Dependency Injection kullan.
- Uygun yerlerde XML Documentation.
- Magic string ve magic number kullanımını sınırla.
- Yapılandırma değerleri appsettings ve güvenli yapılandırma mekanizmaları üzerinden yönetilir; secret'lar düz metin olarak `appsettings.json` içinde tutulmaz.
- Hata yönetimi merkezidir; kullanıcıya stack trace gösterilmez.
- Kullanıcıya görünen metinler koda gömülmez; kaynak dosyalarından gelir (TR, EN, DE).
- **Türkçe karakter kuralı:** Kültüre duyarsız `ToLower()`/`ToUpper()` kullanma. Karşılaştırmalarda `StringComparison` açıkça belirtilir; tanımlayıcılar için ordinal, kullanıcıya görünen metinler için kültüre duyarlı karşılaştırma kullanılır. Türkçe karakterli arama ve sıralama testlerle doğrulanır.
- Ürün adı ve marka bilgileri koda gömülmez; yapılandırma ve tema değişkenlerinden gelir.

---

## 5. Güvenlik kuralları

- Güvenlik açıkları kabul edilebilir teknik borç olarak bırakılmaz.
- Parolalar, 2FA secret'ları ve recovery code'lar asla düz metin saklanmaz. Identity'nin `AspNetUserTokens` tablosundaki varsayılan düz metin saklama davranışı kabul edilemez.
- Parola, token, 2FA secret, recovery code, API anahtarı ve hassas kişisel bilgiler loglanmaz.
- İstemci hiçbir zaman dosya yolu göndermez. Medya, görsel ve altyazı erişimi ID ile yapılır; çözülen yolun kayıtlı kütüphane klasörlerinin içinde kaldığı doğrulanır.
- Kütüphane erişim yetkisi ve ebeveyn kontrolü yalnızca UI'da değil; streaming, görsel, arama, API ve SignalR uçlarının tamamında uygulanır.
- Kütüphane silme veya klasör çıkarma, diskteki medya dosyalarına asla dokunmaz. Uygulama medya klasörlerine hiçbir şey yazmaz; üretilen görseller cache dizinine yazılır.
- Yönetici kurtarma (`reset-admin`) yalnızca sunucu bilgisayarında, komut satırından çalışır; ağ üzerinden tetiklenebilecek bir karşılığı olamaz.

---

## 6. Frontend kuralları

Yalnızca **Bootstrap 5** (5.3.x) ve yerel Bootstrap Icons kullan. Dark/light tema için Bootstrap 5.3 renk modu (`data-bs-theme`). Hedef: sıradan bir admin paneli değil, sinematik ve özgün bir medya platformu.

**Yasak:**
- Tailwind, Bulma, Foundation, Material UI, jQuery.
- Inline `<style>` blokları.
- Sayfa bazlı veya component bazlı CSS dosyaları (Blazor CSS isolation dahil).
- Statik stil içeren `style` attribute'u.
- Gereksiz JavaScript.

**İzin verilen:**
- **Tek merkezi Sass tema katmanı:** Bootstrap Sass değişkenlerinin ezilmesi, Bootstrap Utility API ile yeni utility'ler ve az sayıda yeniden kullanılabilir tema sınıfı (poster kartı, backdrop overlay, yatay kaydırma şeridi, oynatıcı kontrolleri gibi). Yeni bir tema sınıfı eklemeden önce aynı sonucun Bootstrap sınıflarıyla elde edilip edilemeyeceğini değerlendir.
- **`style` attribute'u yalnızca çalışma zamanında hesaplanan değerler için**, tercihen CSS custom property olarak: `style="--mm-progress: 42%"`. **CSP notu (İB 5.8):** CSP `style-src 'self'` olduğu için sunucuda çizilen işaretlemede `style` özniteliği çalışmaz; böyle değerler tema sınıflarıyla (ör. `.mm-fill-0` … `.mm-fill-100`) verilir, JS ile güncellenen değerler CSSOM (`element.style.setProperty`) ile yazılır.
- **JavaScript yalnızca** Bootstrap bileşenleri, video oynatıcı ve zorunlu istemci etkileşimleri için; vanilla JS (hls.js istisnası hariç).

Marka renkleri, fontlar ve köşe yarıçapları yalnızca tema katmanındaki değişkenlerden gelir. Varsayılan tema sinematik koyu temadır. Erişilebilirlik hedefi WCAG 2.2 AA'dır; tüm işlevler klavyeyle kullanılabilir olmalıdır.

---

## 7. Test kuralları

- Testler her özellikle birlikte yazılır; son aşamaya bırakılmaz.
- xUnit + NSubstitute. Integration testler `WebApplicationFactory` ve gerçek SQLite ile yazılır; EF Core InMemory provider kullanılmaz.
- FFmpeg gerektiren testler FFmpeg bulunmadığında atlanır.
- Otomatik testler için medya dosyaları test sırasında FFmpeg ile sentetik olarak üretilir; depoya video veya fotoğraf dosyası eklenmez.
- Depo kökündeki `TestVideo/` klasörü kullanıcının kişisel test medyasıdır: **asla commit edilmez** (`.gitignore`'da), içeriği silinmez veya değiştirilmez, otomatik testler ona bağımlı olamaz. Onu kullanan isteğe bağlı testler klasör yoksa atlanır.
- Testler birbirinden bağımsız çalışır.

---

## 8. Tamamlanma kriteri

Bir özellik ancak şu koşullar sağlandığında tamamlanmış sayılır:

- Kod yazılmıştır ve mimariye uygundur.
- Uyarısız derlenmektedir.
- İlgili testler yazılmış ve geçmektedir.
- Güvenlik gereksinimleri karşılanmıştır.
- UI entegrasyonu tamamlanmıştır.
- Çoklu dil metinleri eklenmiştir.
- Hata durumları ele alınmıştır.
- İlgili dokümantasyon güncellenmiştir.
