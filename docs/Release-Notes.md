# Sürüm notları

## v1.0.0 (2026-12)

İlk sürüm. Windows 11 üzerinde hizmet olarak çalışan, tamamen çevrimdışı, ev içi medya sunucusu ve fotoğraf galerisi.

### Neler var

- **Kütüphaneler:** Film, dizi, kişisel video ve fotoğraf kütüphaneleri. Birden çok klasör, USB disk desteği ("erişilemiyor" durumu, kayıt silinmez), klasör izleme ve zamanlanmış tarama. Taşınan dosyalar parmak iziyle tanınır.
- **Metadata:** Yalnızca yerel kaynaklardan: NFO, gömülü etiketler, dosya ve klasör adı, EXIF. Elle düzenleme. Videodan kare veya yüklenen görselle kapak. İnternetten hiçbir bilgi veya görsel indirilmez.
- **Oynatma:** Tarayıcıda doğrudan oynatma. Gerekirse anında HLS dönüştürme: NVIDIA NVENC, yoksa libx264. Ses dili, harici ve gömülü altyazı (SRT, ASS, VTT, PGS yakma), devam etme, sıradaki bölüm, giriş/kapanış atlama, oynatma hızı ve kalite seçimi.
- **Fotoğraflar:** Zaman çizelgesi, klasör albümleri, "Bu gün geçmişte", tam ekran görüntüleyici, EXIF bilgisi, galeride video.
- **Kişisel listeler:** Favoriler, izleme listesi, izleme geçmişi, koleksiyonlar, öneriler, uygulama içi bildirimler.
- **Arama:** Türkçe ve Almanca karakterlere duyarsız tam metin araması (FTS5); film, dizi, bölüm, video, fotoğraf ve kişiler.
- **Kullanıcılar ve güvenlik:**
  - Roller: süper yönetici, yönetici, aile yöneticisi, kullanıcı, çocuk.
  - Kütüphane bazında erişim ve yaş sınırı; bütün uçlarda uygulanır.
  - Davet kodları, iki adımlı doğrulama (şifreli saklanır), kurtarma kodları, oturum yönetimi.
  - Kilitleme ve hız sınırı, denetim kaydı.
  - Yalnızca yerel ağdan HTTPS erişimi; sunucu kendi sertifikasını üretir.
- **Yönetim:** Pano, işler ekranı (canlı ilerleme, iptal, tekrar deneme), etkin yayınlar, sunucu ayarları, depolama yönetimi, log indirme.
- **Yedekleme:** Zamanlanmış ve elle yedek, saklama sayısı, doğrulama, parolalı taşınabilir anahtar, bakım modunda geri yükleme, güncelleme öncesi otomatik veritabanı yedeği.
- **Kurulum:** `install.ps1`, `update.ps1` (otomatik geri dönüş), `uninstall.ps1` (veri korunur). Güvenlik duvarı yalnızca özel ağ ve yerel alt ağ. İsteğe bağlı giden bağlantı engeli.
- **Arayüz:** Türkçe, İngilizce, Almanca. Koyu (varsayılan) ve açık tema. Telefon, tablet ve masaüstüne uyumlu. WCAG 2.2 AA hedefi.

### Ölçülen performans

Hedef ölçekte (10.000 film, 50.000 bölüm, 100.000 fotoğraf):

- Sayfa yanıtları p95 ≤ 141 ms.
- Arama p95 169 ms.
- Arama dizininin baştan kurulması 57 sn.
- Değişmemiş 160.000 dosyanın yeniden taranması 10,6 sn.
- NVENC ile dönüştürme başlatma 0,84 sn, sarma 1,04 sn; iki eşzamanlı 4K→1080p dönüştürme 3,3× hızda.

Ayrıntılar: [Performance.md](Performance.md).

### Bilinen sınırlar

- Kişi fotoğrafları yok; kişiler yalnızca adla listelenir.
- Bir içeriği elle "izlendi" olarak işaretleme yok; izlenme durumu oynatma ilerlemesinden gelir.
- Otomatik giriş (intro) algılama yok. Giriş, özet ve kapanış işaretleri oynatıcıda elle konur; istenirse sezonun işaretsiz bölümlerine de uygulanır.
- Sanal albüm, harita, yüz tanıma, HEIC/RAW önizlemesi yok.
- HDR videolardan üretilen kapaklar soluk görünebilir (tone mapping yok).
- Kullanıcının kendi hesabını silmesi ve kişisel veri dışa aktarımı yok; hesapları yönetici siler.
- Ses/altyazı dili tercihi hesapta değil, tarayıcıda saklanır.
- Müzik kütüphanesi yok.

### Sürüm öncesi yapılacak elle kontroller

Bu sürümün otomatik testleri FFmpeg 9.0.2 ile geçmiştir: 1.408 test, 0 başarısız; yalnızca isteğe bağlı ölçek ve kişisel test videosu testleri atlandı (kişisel videolarla test ayrıca geçti). Aşağıdakiler gerçek donanım ve FFmpeg ile elle yapılır:

- [Installation.md](Installation.md) → "Kurulum denetim listesi": hizmet, güvenlik duvarı, ACL, yeniden başlatma, geri yükleme sonrası yeniden başlama, update geri dönüşü.
- [Performance.md](Performance.md) → "Elle ölçülecek metrik": Direct Play başlatma (tarayıcıda). Bellek hedefinin FFmpeg dahil yorumlanıp yorumlanmayacağı kararı.
- [Security-Audit.md](Security-Audit.md) → tarama, oynatma ve dönüştürme sırasında dış bağlantı izleme.
- [Accessibility.md](Accessibility.md) → klavye, 320 px, NVDA, Lighthouse.
- Tarayıcı kontrolleri: galeri görüntüleyici, bildirim zili, işler ekranı canlı güncellemesi, yönetim ekranları.
