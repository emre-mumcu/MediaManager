# ADR-0032: Identity çekirdeği — konum, ad normalleştirme, tarih istisnası

- **Durum:** Kabul edildi · **Tarih:** 2026-11-29 · **İB:** 5.1

## Bağlam

Phase 5'te ASP.NET Core Identity (Guid anahtar, ADR-0009) eklenir. 2FA sırlarının saklanması ADR-0013'te kararlaştırıldı. İB 5.1'de dört ek konu çıktı:

1. `ApplicationUser`, `IdentityUser<Guid>` tipinden türer. Domain hiçbir çatıya bağımlı olamaz (CLAUDE.md §3).
2. Identity'nin varsayılan ad normalleştiricisi `ToUpperInvariant` kullanır. "İlker" → "İLKER", ama "ilker" → "ILKER" olur; kullanıcı adını farklı harf büyüklüğüyle yazan Türk kullanıcı giriş yapamaz (ADR-0021'deki sorunun aynısı).
3. Identity'nin `LockoutEnd` özelliği `DateTimeOffset` tipindedir. ADR-0010 bu tipi yasaklar, çünkü SQLite'ta sıralanamaz.
4. Phase 3'ten kalan izleme verisi geçici `LocalDevelopmentUser` kimliğine bağlıdır. Bu kimliğin `AspNetUsers` tablosunda satırı yoktur.

## Karar

1. **Konum:** `ApplicationUser`, `ProtectedUserStore`, `TurkishLookupNormalizer` ve `IdentitySetup` Infrastructure'daki `Identity` klasöründedir. Rol adları (`AppRoles`) Application'dadır, çünkü yetki kuralları onlara başvurur. Application ve Domain Identity tiplerini görmez; kullanıcı kimliği `ICurrentUser.UserId` (Guid) ile taşınır.
2. **Tek bağlam:** `MediaDbContext` artık `IdentityDbContext<ApplicationUser, IdentityRole<Guid>, Guid>` tipindedir. Identity tabloları aynı SQLite dosyasında ve aynı migration zincirindedir (`P5_1_Identity`).
3. **Ad normalleştirme:** `ILookupNormalizer`, `TextFolding.Fold` (ADR-0021) ile değiştirilir.
   - "İlker", "ilker" ve "ILKER" aynı hesaba çözülür.
   - Birbirine çok benzeyen adlar ("Ayşe" ve "Ayse") iki ayrı hesap olamaz.
   - Kullanıcı adında Türkçe harfler serbesttir (`AllowedUserNameCharacters` boş).
4. **`LockoutEnd`:** `UtcDateTimeOffsetConverter` ile UTC `DateTime` olarak saklanır. Bu, ADR-0010'un tek istisnasıdır; `Model_has_no_DateTimeOffset_properties` testi yalnızca bu dönüştürücüyü taşıyan özellikleri kabul eder.
5. **Roller** migration ile sabit kimliklerle tohumlanır: SuperAdmin, Admin, FamilyAdmin, User, Child.
6. **Politika** (Architecture §5.1, kullanıcı kararları):
   - En az 10 karakter, kompozisyon kuralı yok; yaygın parola listesi yok.
   - 5 hatalı denemede 15 dakika kilit.
   - E-posta yok; hesap onayı istenmez.
7. **Kullanıcıya bağlı yabancı anahtarlar** (`UserItemData.UserId`, `BackgroundJob.RequestedByUserId`) İB 5.3'te eklenir. O iş biriminde `LocalDevelopmentUser` kaldırılır ve verisi ilk SuperAdmin'e aktarılır; anahtarı şimdi eklemek mevcut satırları sahipsiz bırakırdı.

## Alternatifler

- **Ayrı bir Identity `DbContext`:** İki bağlam aynı SQLite dosyasına iki ayrı migration zinciriyle yazardı ve kullanıcıya bağlı tablolar arasında yabancı anahtar kurulamazdı; reddedildi.
- **`ApplicationUser` Domain'de:** Domain'in Identity paketine bağımlı olması gerekirdi; reddedildi.
- **Varsayılan normalleştirici ve kültüre duyarlı `ToUpper("tr-TR")`:** "ilker" doğru eşleşir, ama İngilizce yazılan "ILKER" ("I" → "ı") yanlış eşleşir. `TextFolding` her iki yönü de çözer.

## Sonuçlar

- `IdentityStoreTests` (14 test) şunları doğrular:
  - Authenticator anahtarı veritabanında şifreli (S7); çözülemeyen anahtar "yok" sayılır.
  - Recovery code'lar hash'li ve tek kullanımlık; büyük/küçük harf ve boşluk farkı yok sayılır.
  - Türkçe adlar harf büyüklüğünden bağımsız bulunur; benzer adlar ikinci kez kayıt olamaz.
  - Parola uzunluk kuralı ve 5 denemede kilit çalışır.
  - Roller tohumlanmıştır; kullanıcı kimliği GUID v7, tarihler UTC'dir.
- Data Protection anahtar halkası kaybolursa authenticator anahtarları çözülemez. Kurtarma yolu recovery code veya `reset-admin`'dir (İB 5.7). Yedekleme anahtar dizinini içermelidir (Phase 10).
