# ADR-0033: Yerel metadata birleştirme; gömülü başlık istisnası; dil ve ülke kodları

- **Durum:** Kabul edildi · **Tarih:** 2026-12-01 · **İB:** 6.5a

## Bağlam

P0 §6 metadata kaynaklarını şu sırayla tanımlar:

1. Kullanıcı düzenlemeleri (kilitli alanlar).
2. Yerel NFO.
3. Videonun gömülü etiketleri (FFprobe).
4. Dosya adı ve klasör yapısı.

Uygulamada gömülü `title` etiketi sık sık bozuktur: sürüm adı (`Film.2010.1080p.x264-GRP`) veya web adresi olur. Katı sıra, dosya adından düzgün ayrıştırılmış başlığı bu değerle ezer. P0 ayrıca "dil ve ülke" alanlarını düzenlenebilir sayar, ama veri modelinde karşılıkları yoktu.

Kullanıcı kararları (2026-12-01):

- Gömülü başlık yalnızca "temiz görünüyorsa" kullanılır.
- Dil ve ülke kod olarak saklanır.

## Karar

1. **Birleştirme:** `LocalMetadataService` bir öğenin bütün kaynaklarını her seferinde yeniden okur:
   - NFO: diskten, salt okunur.
   - Gömülü etiketler: `MediaFile` üzerinde saklanan değerler.
   - Dosya adı: yol yeniden ayrıştırılır.

   Her alan için sırayla NFO → gömülü → dosya adı değeri seçilir. Kullanıcının kilitlediği alanlara (`LockedFields`) dokunulmaz. Böylece kaynak sırası, hangi işin (tarama veya analiz) önce çalıştığından bağımsızdır.
2. **Gömülü başlık istisnası (P0 §6, onaylanmış istisna):** Gömülü başlık, dosya adı başlığının önüne ancak "temiz" ise geçer. Temiz değilse dosya adı başlığı kalır. Şunlar temiz sayılmaz:
   - Adres içerenler (`www.`, `http`).
   - Uzantı içerenler (`.mkv` …).
   - Sürüm, çözünürlük veya codec belirteci taşıyanlar (`1080p`, `x264`, `BluRay`, `WEB-DL` …).
   - Sözcük ayracı olarak nokta veya alt çizgi kullananlar (`The.Matrix.1999`).

   Gömülü yıl, tür ve açıklama P0 sırasına aynen uyar.
3. **Dil ve ülke:**
   - `MediaItem.OriginalLanguage`: ISO 639-2/B kodu (altyazılarla aynı biçim, `tur`).
   - Ülkeler: `MediaItemCountry` tablosunda ISO 3166-1 alpha-2 kodları (`TR`, `US`).
   - NFO'daki ülke adları (`Turkey`, `Türkiye`, `Deutschland`) .NET `RegionInfo` ile çevrimdışı olarak koda çevrilir; tanınmayan ad atlanır.
   - Arayüz adları kullanıcının dilinde gösterir.
4. **NFO güvenliği:**
   - Dosya en fazla 1 MB okunur.
   - XML DTD işleme kapalıdır, dış kaynak çözücü yoktur (XXE yok).
   - Yol, kayıtlı kütüphane klasörü içinde doğrulanır.
   - Uygulama NFO yazmaz (medya klasörleri salt okunurdur).

## Alternatifler

- **Katı P0 sırası:** Bozuk başlıklar elle düzeltilmek zorunda kalır. Reddedildi (kullanıcı kararı).
- **Gömülü başlığı hiç kullanmamak:** Etiketleri düzgün bakılmış kişisel arşivlerde iyi başlıklar kaybolur. Reddedildi.
- **Dil ve ülke serbest metin:** Dile göre tutarlı gösterim ve filtreleme yapılamaz. Reddedildi.
- **Kaynak bazında alan kökeni saklamak:** Her alanın hangi kaynaktan geldiğini tutmak gerekirdi. Her seferinde yeniden hesaplamak daha basit ve tutarlı olduğu için reddedildi.

## Sonuçlar

- Tarama ve analiz sonrasında değişen öğeler için birleştirme yeniden çalışır; NFO'nun değişiklik zamanı öğede tutulur.
- Gömülü etiketler `MediaFile` sütunlarında saklanır (FFprobe yeniden çalışmadan birleştirme yapılabilsin diye).
- "Temiz başlık" sezgiseldir; yanlış karar verdiğinde kullanıcı başlığı düzenleyip kilitler (İB 6.5b).
