# ADR-0031: Dile bağımsız hata kodları ve iş mesajları

- **Durum:** Kabul edildi · **Tarih:** 2026-11-29 · **İB:** 4.6

## Bağlam

CLAUDE.md §4 ve Phase 4 kabul kriteri, kullanıcıya görünen metinlerin koda gömülmemesini ve TR/EN/DE kaynak dosyalarından gelmesini ister. İB 4.6 öncesinde Application ve Domain katmanlarından arayüze üç yoldan Türkçe metin ulaşıyordu:

1. `LibraryService` hata mesajlarını Türkçe metin olarak döndürüyordu. Ayrıca `DomainException.Message` değerini doğrudan arayüze veriyordu, oysa sınıfın kendi belgesi "kullanıcıya doğrudan gösterilmez" diyor.
2. İş işleyicileri `BackgroundJob.ProgressText` sütununa Türkçe ilerleme metni yazıyordu ("120 dosya tarandı, 4 yeni").
3. Başarısız işin `Error` alanı teknik istisna mesajını içeriyordu.

Kullanıcı kararı (2026-11-29): Hatalar ve ilerleme kod ve anahtarla taşınacak; ilerleme mevcut sütunda saklanacak. İş hatalarının ham teknik mesajı gösterilmeye devam edecek.

## Karar

1. **Domain:** `DomainException`, `DomainErrorCode` taşır. Kullanıcı girdisinden doğan ihlaller kodla fırlatılır: `LibraryNameInvalid`, `FolderPathNotAbsolute`, `FolderPathTooLong`, `FolderAlreadyInLibrary`, `FoldersNested`. İç tutarlılık hataları `Unspecified` kalır. Mesaj yalnızca log içindir.
2. **Application:** `OperationResult.Error` metin değil, `LibraryError` enum değeridir. `LibraryService` kendi kurallarını (`UnsupportedKind`, `NameTaken`, `LibraryNotFound`) doğrudan, domain ihlallerini `OperationResult.Fail(DomainException)` ile koda çevirir. Bilinmeyen ihlal `Invalid` olur; kullanıcıya genel mesaj gösterilir.
3. **İş ilerlemesi:** `IJobProgress.Report(double, JobMessage?)` çağrılır.
   - `JobMessage`, bir `JobMessageKind` ve tamsayı argümanlardan oluşur.
   - `ProgressText` sütununda `Tür;1;2` biçiminde, kültürden bağımsız saklanır (ör. `ScanProgress;120;4`). Şema değişmedi.
   - `JobSummary.Message` ayrıştırılmış değeri taşır. Eski sürümün serbest metni veya bozuk bir değer `null` olur ve gösterilmez.
4. **Arayüz:**
   - `EnumText` kaynağı `Tür.Değer` anahtarlarıyla enum adlarını, hata metinlerini ve iş mesajı kalıplarını (`{0} dosya tarandı, {1} yeni`) tutar.
   - `EnumDisplay.Display(...)` biçimlendirir. Sınır değerleri (ad ve yol uzunluğu) domain sabitlerinden argüman olarak verilir.
5. **İş hatası:** `BackgroundJob.Error` teknik özet olarak saklanır ve kütüphane sayfasında olduğu gibi gösterilir (kullanıcı kararı). Ayrıntı logdadır. Yönetim panelinin iş ayrıntısı Phase 10'da gelir.
6. Form doğrulaması (zorunlu alan, uzunluk, mutlak yol) DataAnnotations ile değil domain kurallarıyla yapılır. Hata, kodu üzerinden kullanıcının dilinde gösterilir. Böylece doğrulama metinleri de yerelleştirilir ve kural tek yerde kalır.

## Alternatifler

- **İlerleme için yeni sütunlar** (`ProgressKey`, `ProgressArgs`): Daha açık bir şema olurdu ama bir migration daha gerektirir. Kullanıcı mevcut sütunu seçti.
- **Arayüzde mesaj metnini eşleştirip çevirmek:** Kırılgan; reddedildi.
- **DataAnnotations yerelleştirmesi (`ErrorMessageResourceType`):** `.resx` için üretilmiş statik sınıf gerektirir ve kural iki yerde (attribute ve domain) tutulur; reddedildi.
- **İş hatasında yalnızca genel mesaj:** Kullanıcı, ev içi kullanımda teknik mesajın görünmesini tercih etti.

## Sonuçlar

- `EnumDisplayTests` her dilde şunları doğrular: arayüzde gösterilen her enum değerinin metni var, mesaj ve hata biçimleri argümanlarıyla doğru üretiliyor.
- `JobMessageTests` saklama biçimini, eski ve bozuk değerlerin yok sayılmasını ve kültürden bağımsızlığı doğrular.
- `ResourceFilesTests.Razor_markup_has_no_hardcoded_turkish_text`, Razor işaretlemesinde (yorumlar dışında) Türkçeye özgü harf bulunmadığını doğrular. Sezgisel bir korumadır.
- Yeni bir kullanıcı hatası veya iş mesajı eklemek iki adımdır: enum değeri ve üç dilde `EnumText` anahtarı. Eksik anahtar test tarafından yakalanır.
