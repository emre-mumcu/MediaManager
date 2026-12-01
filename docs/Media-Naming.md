# Medya Adlandırma Kuralları

> Bu belge, medya klasörlerini düzenleyen kullanıcı ve projeye katkı veren geliştirici içindir. Tarayıcının dosya ve klasör
> adlarından içeriği nasıl tanıdığını anlatır (P0 §6). Kurallar `Application/Scanning/Naming` altındaki ayrıştırıcılarda,
> örnekler `tests/MediaManager.Application.Tests/Scanning/Naming/naming-cases.txt` test setindedir (250'den fazla olgu).
> İB 6.8 itibarıyla günceldir. İşleme (probe, metadata, görseller) [Media-Processing.md](Media-Processing.md) belgesindedir.

Bütün kurallar büyük/küçük harfe duyarsızdır ve kültürden bağımsız çalışır. Dosya adında boşluk yoksa nokta ve alt çizgi
sözcük ayracı sayılır (`The.Matrix.1999` → "The Matrix").

## Filmler (Movies kütüphanesi)

| Örnek | Sonuç |
|---|---|
| `Inception (2010)\Inception (2010).mkv` | Inception, 2010 |
| `The Matrix [1999].mp4` | The Matrix, 1999 |
| `The.Matrix.1999.1080p.BluRay.x264.mkv` | The Matrix, 1999 (sürüm etiketleri atılır) |
| `Eşkıya (1996)\esk.avi` | Eşkıya, 1996 (yıl dosya adında yoksa klasörden) |
| `Blade Runner 2049 (2017).mkv` | Blade Runner 2049, 2017 (parantezli yıl tercih edilir) |

- **Yıl zorunludur.** Yılı bulunamayan video "eşleşmemiş içerik" olur; elle eşleştirilebilir (İB 6.7).
- Baştaki yayın grubu etiketi atılır: `[Group] Film (2015)` → "Film".

### Sürümler

Parantezli yıldan sonra ` - Etiket` veya `[Etiket]`:

- `Film (2010) - 1080p.mkv`, `Film (2010) - 4K.mkv`, `Film (2010) - Director's Cut.mkv`, `Film (2010) [Extended Edition].mkv`

Aynı filmin sürümleri tek bir içerikte birleşir. Birleştirme ölçütü ayrıştırılan ad ve yıldır; farklı klasörlerdeki dosyalar da birleşir. Sürüm etiketi ve parça numarası aynı olan ikinci dosya (ör. iki diskte aynı film) yine eklenir, ama "kopya" tarama sorunu olarak raporlanır. İçerik sayfasında sürüm seçilerek oynatılır. Noktalı sürüm etiketleri (`Film.2010.1080p.BluRay`) sürüm adı sayılmaz.

### Çok parçalı dosyalar

`cd1`, `dvd1`, `part1`, `pt1`, `disc1`, `disk1` (ayraçlı, bitişik veya köşeli parantez içinde): `Film (2010) cd1.avi`,
`Film (2010)\cd2.avi`, `Film (2010) [DVD1].mkv`.

Parça yalnızca yıldan sonra (yıl yoksa adın sonunda) aranır. Böylece `Harry Potter and the Deathly Hallows Part 1 (2010)`
başlığın parçası kalır.

## Diziler (TV Shows kütüphanesi)

Önerilen yapı: `Dizi Adı (2015)\Season 01\Dizi Adı S01E02 - Bölüm Adı.mkv`. Dizi adı kütüphane kökündeki ilk klasörden alınır;
dosya kökteyse dosya adındaki bölüm kalıbından önceki metin kullanılır.

Bölüm kalıpları, denenme sırasıyla:

| Kalıp | Örnek |
|---|---|
| Sezon + bölüm | `S01E02`, `s1e2`, `S01.E02` |
| Çok bölümlü | `S01E01-E02`, `S01E01E02`, `S01E01-02`, `S01E01-S01E02` (aralıkta boşluk olmaz) |
| Çarpı biçimi | `1x02`, `1x02-03`, `1x02-1x03` |
| Sözcüklerle | `Season 1 Episode 2`, `Sezon 1 Bölüm 2`, `Staffel 1 Folge 2`, `2. Sezon 5. Bölüm` |
| Sezon klasöründe | `E02`, `Ep 2`, `Episode 2`, `Bölüm 2`, `5. Bölüm`, `Folge 2` |
| Yayın tarihi | `Dizi 2024-01-15`, `Dizi 2024.01.15` (sezon ve bölüm numarası yok) |
| Mutlak numara (anime) | `Dizi - 012`; sezon klasörden, yoksa 1 |

**Sezon klasörleri:**
- `Season 01`, `Season 1`, `Sezon 1`, `1. Sezon`, `S01`, `Staffel 1`, `Saison 1`, `Temporada 1`.
- `Specials`, `Özel Bölümler` ve `Season 0` özel bölümlerdir (sezon 0).

Bölüm kalıbından sonraki metin bölüm adıdır: `Breaking Bad - S01E02 - Cat's in the Bag.mkv`. Bölüm adındaki sürüm etiketleri atılır.

Tanınmayan biçimler:
- `Dizi 01.mkv`: tek başına sayı, ayraçsız. "Eşleşmemiş içerik" olur.
- `Episode 3.mkv`: sezon klasörü dışında, yalnızca bölüm sözcüğü. "Eşleşmemiş içerik" olur.

**Tarayıcı bölümleri nasıl kaydeder (İB 6.4a):**
- **Dizi:** Ayrıştırılan dizi adı ve yılı aynı olan bölümler tek dizide toplanır. Farklı klasörlerdeki veya disklerdeki dosyalar da dahildir.
- **Sezon:** Sezon numarası klasörden veya dosya adından alınır.
- **Yayın tarihli bölümler:** Yayın yılı numaralı sezona gider (`Dizi 2024-01-15` → sezon 2024) ve tarihe göre sıralanır (kullanıcı kararı).
- **Bölüm:** Bölüm numarasıyla, numara yoksa yayın tarihiyle tanınır. Aynı bölümün ikinci dosyası da eklenir, ama "kopya" tarama sorunu olarak raporlanır.
- **Adsız bölüm ve sezon:** Bölüm adı yoksa arayüz "2. Bölüm" gösterir. Sezonlar "1. Sezon" veya "Özel bölümler" olarak gösterilir.
- **Dizi ekstraları:** `Dizi (2015)\Trailers\…` veya `Dizi (2015)\Season 01\Extras\…` diziye bağlanır. Sahip, bölüm dosyaları ekstranın klasöründe veya altında olan tek dizidir.

## Ekstralar ve fragmanlar

| Yöntem | Örnek | Ait olduğu içerik |
|---|---|---|
| Klasör | `Film (2010)\Trailers\Fragman.mkv` | Klasörün üstündeki içerik |
| Ek | `Film (2010)\Film (2010)-trailer.mkv` | Aynı klasördeki içerik |

**Ekstra türleri:**

| Tür | Klasör adları | Ekler |
|---|---|---|
| Fragman | `Trailers`, `Fragmanlar` | `-trailer` |
| Kamera arkası | `Featurettes`, `Behind The Scenes`, `Making Of`, `Interviews`, `Kamera Arkası` | `-featurette`, `-behindthescenes`, `-interview` |
| Silinen sahne | `Deleted Scenes`, `Silinen Sahneler` | `-deleted`, `-deletedscene` |
| Diğer | `Extras`, `Ekstralar`, `Scenes`, `Shorts`, `Other`, `Bonus` | `-scene`, `-short`, `-other`, `-extra` |

Ekstralar ana listelerde gösterilmez; ait oldukları içeriğin sayfasında "Ekstralar" şeridinde listelenir. Videos kütüphanesinde ekstra kuralı uygulanmaz.

**Sahibin bulunması (İB 6.3):** Ekstranın ait olduğu klasörde dosyası olan film sahibidir. Klasörde birden çok film varsa (`Alien (1979).mkv`, `Aliens (1986).mkv`, `Aliens (1986)-trailer.mkv`), ekstra dosyasının adı hangi filmin adıyla başlıyorsa o seçilir (en uzun eşleşme). Sahip bulunamazsa ekstra eşleşmemiş içerik olarak eklenir ve tarama sorunu yazılır. Ebeveyn kontrolünde ekstra, kendi derecesi yoksa sahibinin derecesini taşır.

## Kişisel videolar (Videos kütüphanesi)

Her video, sürüm etiketleri temizlenmiş dosya adıyla eklenir. Yıl, sürüm veya bölüm aranmaz.

## Yok sayılan dosyalar

Tarayıcı şunları hiç kaydetmez:
- Örnek dosyalar: `sample` klasörü, `-sample` veya `.sample` eki, `sample.mkv`.
- NAS ve Windows sistem klasörleri: `@eaDir`, `#recycle`, `#snapshot`, `$RECYCLE.BIN`, `System Volume Information`, `lost+found`, `.Trash`.
- Nokta ile başlayan gizli klasör ve dosyalar.
- Video olmayan dosyalar: altyazılar, görseller ve NFO ayrıca işlenir.

`..` içeren güvensiz yollar yok sayılmaz, reddedilir ve tarama sorunu olarak kaydedilir.

## Harici altyazılar

Biçim: `<video adı>[.dil][.bayraklar].uzantı`. Uzantılar: `srt`, `ass`, `ssa`, `vtt`, `sub`, `smi`.

| Örnek | Dil | Bayrak |
|---|---|---|
| `Film.srt` | — | — |
| `Film.tr.srt`, `Film.tur.srt`, `Film.Turkish.srt`, `Film.Türkçe.srt` | tur | — |
| `Film.en.forced.srt` | eng | zorunlu (yalnızca yabancı dil konuşmaları) |
| `Film.en.sdh.srt`, `.cc`, `.hi` | eng | işitme engelliler için |
| `Film.tr.default.srt` | tur | varsayılan |

- **Dil kodları** ISO 639-1, ISO 639-2 (B ve T), İngilizce ad veya dilin kendi adıyla yazılabilir.
- **Dillerin saklanma biçimi:** Diller **ISO 639-2/B** biçiminde saklanır (`tur`, `eng`, `ger`, `fre`, `chi`). Bu, FFmpeg ve Matroska'nın gömülü akışlarda bildirdiği biçimdir; harici ve gömülü altyazıların dili böylece karşılaştırılabilir. Bölge eki atılır (`pt-BR` → `por`).
- **`hi` kısaltması:** `hi` Hintçe değil, işitme engelliler bayrağı sayılır.
- **Altyazının bağlanacağı video:** Altyazı aynı klasördeki veya `Subs`, `Subtitles`, `Altyazı`, `Altyazılar` alt klasöründeki videoya bağlanır. Eşleştirme sırası (İB 6.3):
  1. **Tam ad:** `This.Is.srt` → `This.Is.mkv`. Bu durumda addaki dil ve bayraklar yok sayılır, çünkü video adının parçasıdır.
  2. **Dil ve bayraklar çıkarılmış ad:** `Film.tr.forced.srt` → `Film.mkv`.
  3. **Klasördeki tek video:** `Film (2010)SubsTurkish.srt` → klasördeki tek video.

  Hiçbiri tutmazsa altyazı kaydedilmez ve "sahipsiz altyazı" tarama sorunu yazılır.
- **Dil sanılan sözcükler:** Video adının son sözcüğü bir dil koduna benziyorsa (`This.Is.srt`), tam ad eşleşmesi önce denendiği için doğru videoya bağlanır.

## Yerel görseller ve NFO

| Tür | Klasör geneli | Belirli bir video için |
|---|---|---|
| Poster | `poster`, `folder`, `cover`, `default`, `movie`, `show` | `<video adı>-poster` |
| Arka plan | `backdrop`, `fanart`, `background`, `art` | `<video adı>-fanart` |
| Yatay küçük görsel | `thumb`, `landscape` | `<video adı>-thumb`, `<video adı>.jpg` |
| Sezon görseli | `season01-poster`, `season-specials-poster` | — |

- Uzantılar: `jpg`, `jpeg`, `png`, `webp`.
- Videoya özel görsel, yalnızca klasörde o adda bir video varsa o videoya bağlanır.
- Logo ve banner henüz desteklenmez.
- Görseller medya klasöründen okunur, yeniden kodlanıp önbelleğe yazılır; medya klasörüne hiçbir şey yazılmaz.

| NFO | Kapsam |
|---|---|
| `movie.nfo` | Klasördeki film |
| `tvshow.nfo` | Dizi |
| `season.nfo` | Sezon |
| `<video adı>.nfo` | Aynı addaki film veya bölüm |

**NFO içeriği ve öncelik (İB 6.5a, ADR-0033):**
- **Öncelik:** Her alan için sırayla kullanıcının kilitlediği değer → NFO → videonun gömülü etiketi → dosya adı.
- **Gömülü başlık:** Yalnızca "temiz" görünüyorsa kullanılır. Sürüm adı (`Film.2010.1080p.x264-GRP`), adres veya dosya uzantısı içeren başlık yok sayılır; dosya adından ayrıştırılan başlık kalır.
- **Okunan NFO alanları (Kodi/Jellyfin biçimi):**
  - `title`, `originaltitle`, `sorttitle`.
  - `year` (yoksa `premiered`/`aired` yılı), `premiered` veya `aired`.
  - `plot` (yoksa `outline`), `userrating` (1–10).
  - `genre` (birden çok; `Dram / Aile` gibi yazımlar bölünür), `tag`.
  - `country` (ad veya kod; `Türkiye`, `Turkey`, `TR` → `TR`).
  - `set` (koleksiyon), `actor` (`name`, `role`, `order`), `director`, `credits`/`writer`, `producer`.
- **Film NFO'su:** Önce videoyla aynı adlı `.nfo`, yoksa klasördeki `movie.nfo` (kütüphane kökünde `movie.nfo` kullanılmaz).
- **Dizi ve sezon NFO'su:** `tvshow.nfo` dizi klasöründe, `season.nfo` sezon klasöründe aranır.
- **Değişiklik tespiti:** NFO eklenir, değiştirilir veya silinirse sonraki taramada öğe yeniden birleştirilir. Silinen NFO'nun alanları gömülü etikete veya dosya adına döner.
- **Güvenlik:** NFO yalnızca okunur, en fazla 1 MB. DTD ve dış varlık içeren XML reddedilir. Yalnızca adres içeren NFO'lar yok sayılır.

## Tarama nasıl çalışır

- **Ne zaman:** kütüphane veya klasör eklenince; kütüphane sayfasındaki "Tara" düğmesiyle; zamanlanmış olarak (varsayılan 6 saatte
  bir, kütüphane ayarlarından değiştirilir veya kapatılır); "değişiklikleri izle" açıksa sabit diskteki klasörde değişiklikten
  30 sn sonra. Ağ (UNC) klasörleri ve çıkarılabilir diskler izlenmez; zamanlanmış tarama ve disk yeniden bağlanınca yapılan tarama
  onları günceller.
- **Değişmeyen dosyalar** (aynı boyut ve değiştirilme zamanı) yeniden okunmaz.
- **Taşıma ve yeniden adlandırma:** aynı kütüphanede taşınan dosya parmak iziyle tanınır; izleme geçmişi ve düzenlemeler korunur.
- **Çevrimdışı klasör:** bağlantısı kopan disk veya ağ klasöründeki içerik silinmez, "çevrimdışı" gösterilir.
- **Kaybolan dosyalar:** önce "kayıp" işaretlenir, 30 gün sonra kayıtları silinir (`MediaManager:Scanning:MissingRetentionDays`).
  Dosya bu sürede geri gelirse her şey olduğu gibi kalır.
- **Tanınmayan dosyalar:** film veya dizi kütüphanesinde adı ayrıştırılamayan video genel video olarak eklenir ve yöneticilerin
  **Kütüphaneler › Eşleşmemiş içerik** sayfasında listelenir. Dosyayı bu belgedeki kurallara göre yeniden adlandırıp kütüphaneyi
  tarayın ya da içeriği elle düzenleyip "Eşleşti" olarak işaretleyin.
- **Tarama sorunları** (erişilemeyen klasör, güvensiz yol, sahipsiz altyazı, tanınmayan ad) kütüphane sayfasında yöneticilere
  listelenir.
- Tarayıcı medya klasörlerine hiçbir şey yazmaz ve hiçbir dosyayı silmez veya taşımaz.
