# Kullanıcı rehberi

Bu rehber MediaManager'ı tarayıcıdan kullanan aile üyeleri ve sunucuyu yöneten kişi içindir. Kurulum için [Installation.md](Installation.md) belgesine bakın.

MediaManager ev ağınızdaki filmleri, dizileri, kişisel videoları ve fotoğrafları tek yerden izlemenizi sağlar. Tamamen çevrimdışı çalışır: internete bağlanmaz, bilgileri yalnızca sizin dosyalarınızdan okur.

## Bağlanma ve giriş

- Bilgisayar, telefon veya tablette tarayıcıyı açın ve yöneticinin verdiği adrese gidin (ör. `https://evsunucusu:11977`).
- İlk bağlantıda sertifika uyarısı çıkarsa cihaza sunucu sertifikasını bir kez ekleyin ([Installation.md](Installation.md), "Cihazlardan bağlanma ve sertifika").
- Kullanıcı adı ve parolanızla girin. "Beni hatırla" bu cihazda oturumu açık tutar.
- Hesabınızı yönetici oluşturur ya da size bir **davet kodu** verir. Davet koduyla `Hesap oluştur` sayfasından kendi hesabınızı açarsınız. Kod tek kullanımlıktır ve 7 gün geçerlidir.

## Ana ekran ve gezinme

- **Ana sayfa:** "İzlemeye devam et", "Sıradaki bölüm", size önerilenler ve her kütüphanenin son eklenenleri.
- **Kütüphaneler:** Sol menüde (telefonda alttaki menüde) erişiminiz olan kütüphaneler listelenir. Kütüphane sayfasında tür ve etiket filtreleri vardır.
- **Arama:** Üstteki arama kutusu film, dizi, bölüm, video, fotoğraf ve kişilerde arar. Büyük/küçük harf ve Türkçe karakter farkı önemli değildir: "ışık", "ISIK" ve "isik" aynı sonucu verir.
- **Koleksiyonlar, Favoriler, İzleme listesi, Geçmiş:** Sol menüden açılır. Bir içeriğin sayfasındaki kalp ve yer imi düğmeleriyle favorilere ve izleme listesine eklersiniz.
- **Dil ve tema:** Sağ üstteki menüden Türkçe, İngilizce veya Almanca arayüz ile koyu veya açık tema seçilir.

## İzleme

- İçeriğin sayfasında **Oynat**'a basın. Daha önce yarıda bıraktıysanız **Devam et** kaldığınız yerden başlar.
- Cihaz dosyayı doğrudan oynatamıyorsa sunucu görüntüyü anında dönüştürür; başlaması birkaç saniye sürebilir.
- Oynatıcı düğmeleri: oynat/duraklat, 10 sn geri ve ileri, ses, altyazı, tam ekran. **Ayarlar** panelinde ses dili, altyazı, altyazı zamanlaması, oynatma hızı, kalite ve bölümler bulunur.
- Klavye kısayolları:

  | Tuş | İşlev |
  |---|---|
  | Boşluk veya K | Oynat / duraklat |
  | ← / → | 10 sn geri / ileri |
  | ↑ / ↓ | Ses aç / kıs |
  | M | Sesi kapat |
  | C | Altyazıyı aç / kapat |
  | F | Tam ekran |
  | Esc | Paneli kapat |

- Dizilerde giriş, özet ve kapanış bölümleri işaretlenmişse "Girişi atla" düğmesi çıkar. İşaretleri içerik düzenleme yetkisi olanlar oynatıcının **Ayarlar** panelinden koyar ("Atlama işaretleri": Başlangıç, Bitiş, Kaydet). "Sezonun işaretsiz bölümlerine de uygula" seçilirse aynı zamanlar sezonun henüz işareti olmayan bölümlerine de yazılır. Bölüm bitince sıradaki bölüm geri sayımla başlar; **İptal** ile durdurabilirsiniz.
- İçeriğin yaklaşık %90'ını izlediğinizde içerik "izlendi" sayılır. Bu eşikleri yönetici ayarlar.
- Son seçtiğiniz ses ve altyazı dili bu tarayıcıda hatırlanır.

## Fotoğraflar

- Fotoğraf kütüphanesi çekim tarihine göre bir **zaman çizelgesi** olarak açılır; en üstte geçmiş yıllarda bugün çekilenler ("Bu gün geçmişte") gösterilir. Klasörler **albüm** olarak görünür.
- Bir fotoğrafa tıklayınca tam ekran görüntüleyici açılır. ← / → ile önceki ve sonraki fotoğrafa geçilir, Esc ile kapanır. Bilgi panelinde çekim tarihi, kamera ve boyut gösterilir.
- Galerideki videolar aynı görüntüleyicide oynatılır.
- HEIC ve RAW dosyaları listelenir ama önizlemesi gösterilmez.

## Hesabım

Sağ üstteki kullanıcı menüsünden:

- **Parolayı değiştir.**
- **İki adımlı doğrulama:** Telefonunuzdaki doğrulayıcı uygulamayla QR kodunu okutun. Size verilen **kurtarma kodlarını** güvenli bir yere yazın; telefonunuzu kaybederseniz bu kodlarla girersiniz.
- **Oturumlar:** Hesabınızın açık olduğu cihazları görür ve istemediğiniz oturumları kapatırsınız.
- **Bildirimler:** Zil simgesi yeni içerik ve sistem duyurularını gösterir.

## Roller ve kısıtlar

| Rol | Neler yapabilir |
|---|---|
| Süper yönetici | Her şey: kullanıcılar, kütüphaneler, ayarlar, yedekleme ve **geri yükleme** |
| Yönetici | Geri yükleme dışında her şey |
| Aile yöneticisi | Erişebildiği kütüphanelerde içerik bilgilerini düzenler; kendisine bağlı hesapları yönetir |
| Kullanıcı | Erişimi olan kütüphaneleri izler |
| Çocuk | Kullanıcı gibi; ayrıca yaş sınırının üstündeki içerikleri hiçbir yerde göremez (arama, öneriler ve kişi sayfaları dahil) |

Kütüphane erişimi, yaş sınırı, dönüştürme izni ve en yüksek yayın kalitesi her kullanıcı için ayrı ayarlanır.

## Yöneticiler için

**Yönetim paneli** (`/admin`) içerik sayıları, etkin yayınlar, erişilemeyen diskler ve son işleri gösterir. Buradan:

- **Kütüphaneler:** Kütüphane ekleme, klasör ekleme ve çıkarma, tarama. Kütüphane türleri: Filmler, Diziler, Videolar, Fotoğraflar. Dosya adlandırma kuralları [Media-Naming.md](Media-Naming.md), fotoğraflar [Photos.md](Photos.md) belgesindedir. Hizmet olarak kuruluysa yeni bir klasör eklemeden önce `grant-media-access.ps1` ile okuma izni verin. Kütüphaneyi silmek veya klasör çıkarmak diskteki dosyalara **dokunmaz**.
- **İçerik düzenleme:** İçerik sayfasındaki **Düzenle** ile başlık, özet, yıl, tür, etiket ve yaş sınırı değiştirilir. **Görseller** ile kapak için videodan kare seçilir veya görsel yüklenir. Eşleşmeyen dosyalar `Kütüphaneler → Eşleşmeyenler` sayfasındadır.
- **Kullanıcılar ve davetler:** Hesap oluşturma, rol ve kütüphane erişimi, parola ve 2FA sıfırlama, davet kodu üretme ve iptal.
- **İşler:** Tarama, kapak üretimi, bakım ve yedekleme işleri; ilerleme, iptal ve tekrar deneme.
- **Etkin yayınlar:** Kim neyi izliyor, doğrudan mı dönüştürülerek mi.
- **Sunucu ayarları ve sunucu bilgisi:** İzleme eşikleri, eşzamanlı dönüştürme sayısı, kodlayıcı, FFmpeg yolu, sertifika parmak izi ([Configuration.md](Configuration.md)).
- **Denetim kaydı:** Girişler, rol değişiklikleri, silmeler, yedekleme ve geri yükleme; log dosyalarını indirme.
- **Yedekleme ve geri yükleme:** [Backup-Restore.md](Backup-Restore.md).
- **Depolama:** Önbellek boyutu, artık önbellek temizliği ve veritabanı bakımı. SuperAdmin burada veri klasörünü değiştirebilir: veriler taşınmaz, uygulama yeniden başlar; boş klasör yeni kurulum, daha önce kullanılan klasör o veriyle açılır.

Yönetici parolası unutulursa sunucu bilgisayarında `MediaManager.Web.exe reset-admin` komutu kullanılır ([Installation.md](Installation.md)).

## Sık sorulanlar

- **İlk tarama uzun sürüyor:** Çok büyük bir kütüphanenin ilk taraması (ör. 160.000 dosya) 15 dakikayı bulabilir; sonraki taramalar saniyeler sürer. Kapaklar ve içerik bilgileri arka planda tamamlanır.
- **Bir film görünmüyor:** Dosya adı [Media-Naming.md](Media-Naming.md) kurallarına uymuyor olabilir; `Eşleşmeyenler` sayfasına bakın. Yeni eklenen dosyalar klasör izleme sayesinde birkaç dakika içinde görünür; görünmezse yönetici taramayı başlatabilir.
- **Kapak yok veya yanlış:** FFmpeg kurulu değilse videodan kapak üretilemez. Yönetici **Görseller** sayfasından başka bir kare seçebilir.
- **Video başlamıyor:** Dönüştürme gerekiyorsa ve FFmpeg yoksa ya da hesabınızın dönüştürme izni kapalıysa oynatılamaz. Yöneticiye haber verin.
- **"Erişilemiyor" etiketi:** İçeriğin bulunduğu disk takılı değil. Disk takılınca içerik geri gelir; izleme geçmişiniz silinmez.
