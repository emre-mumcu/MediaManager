# MediaManager — Veritabanı Tasarımı

- **Durum:** Onaylandı (Tur 2, 2026-11-29)
- **Tarih:** 2026-11-29
- **Kapsam:** P0 §11, Tur 2 madde 8. Mimari bağlam için [Architecture.md](Architecture.md).

---

## 1. Genel kurallar

| Konu | Karar |
|---|---|
| Yaklaşım | EF Core 11 Code First, migration'lar `Infrastructure/Persistence/Migrations` altında |
| Kimlikler | `Guid` v7 (`Guid.CreateVersion7()`), SQLite'ta TEXT olarak saklanır (ADR-0009). Lookup tabloları (Genre, Tag, ContentRating) de Guid kullanır, tutarlılık için |
| Tarih/saat | UTC `DateTime` (`Kind = Utc`). Okumada değer dönüştürücüsüyle `Utc` işaretlenir. `DateTimeOffset` kullanılmaz (ADR-0010) |
| Süreler | `long` tick (`TimeSpan.Ticks`) |
| Enum'lar | `int` olarak saklanır, değerler açıkça numaralandırılır (sıra değişince veri bozulmasın diye) |
| Metin karşılaştırma | Ad ve başlık sütunlarında görüntü değeri ile **normalize** değer ayrı tutulur (`NormalizedName`, `SortTitle` + `MM_TR` collation, ADR-0021) |
| Yollar | `LibraryFolder.Path` mutlak ve normalize edilmiş (`Path.GetFullPath`, sonda ayraç yok). `MediaFile.RelativePath` klasöre göreli. Mutlak yol hiçbir zaman istemciye gitmez |
| Eşzamanlılık | Düzenlenebilir ana kayıtlarda (`MediaItem`, `MediaLibrary`, `ServerSetting`) `Version` (int) sütunu optimistic concurrency token olarak kullanılır |
| Silme | Fiziksel silme. Kullanıcı verisi korunması gereken yerlerde "kayıp" durumu kullanılır (`MediaFile.State`); soft delete kullanılmaz |
| Query filter | Global query filter **kullanılmaz**. Erişim kontrolü `AccessibleItems` ile açıkça yapılır (ADR-0015); arka plan işlerinin filtresiz çalışması gerekir |

---

### Uygulama durumu

Tablolar ilgili fazda, yalnızca o fazın kullandığı sütunlarla eklenir (Roadmap §3). Eklenen migration'lar:

| Migration | Tablolar | Not |
|---|---|---|
| `P2_4_SystemTables` | ServerSetting, BackgroundJob, AuditLog | Kullanıcı FK'leri İB 5.1'de |
| `P3_1_MediaCore` | MediaLibrary, LibraryFolder, MediaItem (Movie, Video), MediaFile, MediaStream, Artwork, UserItemData | Aşağıdaki tablolardan şu sütunlar henüz yok: MediaLibrary.DefaultContentRatingId; MediaItem: OriginalTitle, Overview, PersonalRating, LockedFields, DateTaken, PresentationKey; Artwork.SourceRelativePath; UserItemData: favori/izleme listesi/seçimler. `MediaFile.Bitrate` ve `MediaStream.Bitrate` `long` |
| `P5_4_Access` | ContentRating (seed), UserLibraryAccess; MediaItem.ContentRatingId, MediaLibrary.DefaultContentRatingId | SQLite tablo yeniden oluşturma uyarısı (FK eklemek için) beklenen bir durumdur |
| `P5_5_Invitations` | Invitation | Kod değil, SHA-256 özeti saklanır |
| `P5_6_Notifications` | Notification | İB 5.6'dan itibaren yeni cihaz girişlerinde yazılır; zil İB 9.3'te |
| `P6_3_Scanner` | ExternalSubtitle, ScanIssue; MediaItem: ParentId, ExtraType, IsUnmatched; MediaFile: Fingerprint, VersionLabel, PartNumber | İndeksler: IX (ParentId) (IndexNumber İB 6.4'te gelince (ParentId, IndexNumber) olur), kısmi IX_MediaFile_Fingerprint_Missing. IsUnmatched kısmi indeksi eşleşmemiş içerik sayfasıyla (İB 6.7) eklenir. MediaItem için SQLite tablo yeniden oluşturma uyarısı beklenen durumdur |
| `P6_4_Series` | MediaItem (Series, Season, Episode türleri); MediaItem: SeriesId (FK NoAction), IndexNumber, IndexNumberEnd, PremiereDate | IX (ParentId) yerini IX (ParentId, IndexNumber) aldı; IX (SeriesId). PremiereDate `DateOnly` (takvim tarihi; saat dilimi kayması olmaz) |
| `P6_5_Metadata` | Genre, Tag, Person, MediaPerson, Collection, CollectionItem, MediaItemGenre, MediaItemTag, MediaItemCountry; MediaItem: OriginalTitle, Overview, PersonalRating, OriginalLanguage, LockedFields, NfoModifiedAt, MetadataRefreshedAt; MediaFile: EmbeddedTitle, EmbeddedYear, EmbeddedGenres, EmbeddedOverview | ADR-0033. Person.SortName/ImagePath ve Collection.Overview henüz yok (İB 6.5b/6.6). Tür, etiket, kişi ve koleksiyon adları `MM_TR` ile sıralanır |
| `P6_6_Artwork` | Artwork: SourceRelativePath, SourceModifiedAt | Yerel görsel değişikliği tespiti (İB 6.6a) |
| `P6_7_Unmatched` | — | Kısmi indeks `IX_MediaItem_Unmatched` (IsUnmatched = 1), eşleşmemiş içerik sayfası (İB 6.7) |
| `P6_9_FileItemStateIndex` | — | `IX_MediaFile_MediaItemId` yerine `IX_MediaFile_MediaItemId_State` (İB 6.9 ölçek düzeltmesi) |
| `P7_1_Chapters` | Chapter | Bölüm işaretleri (İB 7.1); ffprobe `-show_chapters` |
| `P7_7_MediaSegments` | MediaSegment | Intro/outro/özet elle işaretleme (İB 7.7); UX (MediaFileId, Type), dosya silinince cascade |

## 2. İlişki diyagramı (özet)

```mermaid
erDiagram
    MediaLibrary ||--o{ LibraryFolder : "klasörler"
    MediaLibrary ||--o{ MediaItem : "öğeler"
    MediaLibrary ||--o{ UserLibraryAccess : ""
    MediaItem ||--o{ MediaItem : "Parent (Series→Season→Episode)"
    MediaItem ||--o{ MediaFile : "dosyalar / sürümler / parçalar"
    LibraryFolder ||--o{ MediaFile : "konum"
    MediaFile ||--o{ MediaStream : ""
    MediaFile ||--o{ ExternalSubtitle : ""
    MediaFile ||--o{ Chapter : ""
    MediaFile ||--o{ MediaSegment : "intro/outro"
    MediaItem ||--o{ Artwork : ""
    MediaItem ||--o| PhotoMetadata : "yalnızca Photo"
    MediaItem }o--o{ Genre : "MediaItemGenre"
    MediaItem }o--o{ Tag : "MediaItemTag"
    MediaItem ||--o{ MediaPerson : ""
    Person ||--o{ MediaPerson : ""
    Collection ||--o{ CollectionItem : ""
    MediaItem ||--o{ CollectionItem : ""
    ContentRating ||--o{ MediaItem : ""
    User ||--o{ UserItemData : ""
    MediaItem ||--o{ UserItemData : ""
    User ||--o{ PlaybackSession : ""
    User ||--o{ UserSession : ""
    User ||--o{ UserDevice : ""
    User ||--o{ UserLibraryAccess : ""
    User ||--o{ Notification : ""
```

---

## 3. Tablolar

Notasyon: **PK** birincil anahtar · **FK** yabancı anahtar (silme davranışı) · **UX** benzersiz index · **IX** index.

### 3.1 Identity (ASP.NET Core Identity tabloları + eklemeler)

Identity'nin standart tabloları (`AspNetUsers`, `AspNetRoles`, `AspNetUserRoles`, `AspNetUserClaims`, `AspNetUserLogins`, `AspNetUserTokens`, `AspNetRoleClaims`) yeniden oluşturulmaz. Anahtar tipi Guid'dir.

**AspNetUsers ek sütunları (`ApplicationUser`)**

| Sütun | Tip | Not |
|---|---|---|
| DisplayName | TEXT(100) | Zorunlu |
| AvatarPath | TEXT? | `Uploads\` altında göreli yol |
| PreferredCulture | TEXT(10) | Varsayılan `tr-TR` |
| PreferredAudioLanguage | TEXT(3)? | ISO 639-2 |
| PreferredSubtitleLanguage | TEXT(3)? | ISO 639-2; `none` = kapalı |
| IsActive | bool | Pasif kullanıcı giriş yapamaz |
| MustChangePassword | bool | Geçici parola sonrası |
| ManagedByUserId | Guid? | FK → AspNetUsers (SetNull); FamilyAdmin bağı |
| MaxContentRatingAge | int? | Null = sınırsız |
| HideUnratedContent | bool | Ebeveyn filtresi |
| CanTranscode | bool | Varsayılan true |
| MaxStreamingBitrate | int? | kbps; null = sınırsız |
| CreatedAt / LastLoginAt | DateTime / DateTime? | |

`AspNetUserTokens` içinde `AuthenticatorKey` şifreli tutulur. `RecoveryCodes` değerleri hash'lenmiş olarak, `;` ile ayrılmış biçimde saklanır (ADR-0013).

`NormalizedUserName` ve `NormalizedName` değerleri `TextFolding` ile üretilir (ADR-0032). `LockoutEnd` UTC `DateTime` olarak saklanır (ADR-0010 istisnası). Roller (`AspNetRoles`) `P5_1_Identity` migration'ı ile sabit kimliklerle tohumlanır. Kullanıcıya bağlı yabancı anahtarlar (`UserItemData.UserId` → Cascade, `BackgroundJob.RequestedByUserId` → SetNull) İB 5.3'te eklenir.

**UserSession** — sunucu tarafı oturumlar (ADR-0014)

| Sütun | Tip | Not |
|---|---|---|
| Id | Guid | PK; cookie claim `sid` |
| UserId | Guid | FK → AspNetUsers (Cascade) |
| DeviceId | Guid? | FK → UserDevice (SetNull) |
| CreatedAt / LastSeenAt / ExpiresAt | DateTime | `LastSeenAt` en fazla 5 dakikada bir güncellenir; `ExpiresAt` = son etkinlik + 30 gün (kayan) |
| IpAddress | TEXT(45) | |
| RevokedAt | DateTime? | |

IX (UserId, RevokedAt)

**UserDevice**

| Sütun | Tip | Not |
|---|---|---|
| Id | Guid | PK; kalıcı cihaz cookie'sindeki değer |
| UserId | Guid | FK (Cascade) |
| Name | TEXT(100) | User-agent'tan türetilir (ör. "Chrome · Windows"); kullanıcı yeniden adlandırabilir |
| FirstSeenAt / LastSeenAt | DateTime | |

IX (UserId)

**Invitation**

| Sütun | Tip | Not |
|---|---|---|
| Id | Guid | PK |
| CodeHash | TEXT(64) | UX; SHA-256 |
| Role | TEXT(20) | Rol adı; FamilyAdmin yalnızca User/Child oluşturabilir |
| CreatedByUserId | Guid | FK (Cascade) |
| ManagedByUserId | Guid? | FamilyAdmin oluşturduysa |
| LibraryIdsJson | TEXT | Atanacak kütüphane ID listesi (JSON). Kütüphane silinirse kayıt kullanıldığı anda filtrelenir |
| MaxContentRatingAge / HideUnratedContent | int? / bool | Yeni hesabın ebeveyn kontrolü (İB 5.5: Child daveti sınırsız açılmasın diye eklendi) |
| CreatedAt / ExpiresAt | DateTime | Varsayılan süre 7 gün |
| UsedAt | DateTime? | Eşzamanlılık damgası: aynı kod aynı anda iki kez kullanılamaz |
| UsedByUserId | Guid? | FK (SetNull) |

**UserLibraryAccess**

| Sütun | Tip | Not |
|---|---|---|
| UserId | Guid | PK₁, FK (Cascade) |
| LibraryId | Guid | PK₂, FK → MediaLibrary (Cascade) |
| GrantedAt | DateTime | |

IX (LibraryId)

### 3.2 Kütüphaneler ve kaynaklar

**MediaLibrary**

| Sütun | Tip | Not |
|---|---|---|
| Id | Guid | PK |
| Name | TEXT(100) | `COLLATE MM_TR` (menü ve listelerde Türk alfabesi sırası; P4_2). Benzersizlik: UX (NormalizedName) |
| NormalizedName | TEXT(100) | |
| Kind | int | Movies=1, TvShows=2, Videos=3, Photos=4 |
| DefaultContentRatingId | Guid? | FK → ContentRating (SetNull) |
| ScanIntervalMinutes | int | Varsayılan 360 |
| WatchForChanges | bool | Yerel disklerde FileSystemWatcher |
| SortOrder | int | Menüdeki sırası |
| IsEnabled | bool | |
| CreatedAt / UpdatedAt / LastScanAt | DateTime | |
| Version | int | Concurrency token |

**LibraryFolder** — medya kaynağı klasörü

| Sütun | Tip | Not |
|---|---|---|
| Id | Guid | PK |
| LibraryId | Guid | FK → MediaLibrary (Cascade) |
| Path | TEXT(1024) | Mutlak, normalize |
| Status | int | Unknown=0, Online=1, Offline=2, AccessDenied=3 |
| IsNetworkPath | bool | UNC ise true (watcher yok) |
| LastCheckedAt / LastOnlineAt / LastScanAt | DateTime? | |
| StatusMessage | TEXT? | Son hata açıklaması |

UX (LibraryId, Path COLLATE NOCASE) — Windows yolları büyük/küçük harf duyarsızdır. IX (Status).

İç içe klasör kuralı: Aynı kütüphanede bir klasör diğerinin alt klasörü olamaz (Application validasyonu).

### 3.3 Medya öğeleri (TPH, ADR-0011)

**MediaItem** — tek tablo, `Kind` discriminator

| Sütun | Tip | Not |
|---|---|---|
| Id | Guid | PK |
| Kind | int | Movie=1, Series=2, Season=3, Episode=4, Video=5, Photo=6 |
| LibraryId | Guid | FK → MediaLibrary (Cascade) |
| ParentId | Guid? | FK → MediaItem (Cascade). Season→Series, Episode→Season |
| SeriesId | Guid? | FK → MediaItem (NoAction). Episode için dizi ID'si (denormalize, hızlı sorgu) |
| Title | TEXT(500) | |
| OriginalTitle | TEXT(500)? | |
| SortTitle | TEXT(500) | `COLLATE MM_TR`; boşsa Title'dan türetilir ("The", "A" önekleri dikkate alınır) |
| Overview | TEXT? | |
| Year | int? | |
| PremiereDate | DateOnly? | Takvim tarihi (yayın tarihli bölümler; ileride NFO). Saat dilimi dönüşümü uygulanmaz |
| IndexNumber | int? | Sezon no / bölüm no |
| IndexNumberEnd | int? | Çok bölümlü dosya (S01E01-E02) |
| ContentRatingId | Guid? | FK → ContentRating (SetNull). Null ise kütüphane varsayılanı geçerli |
| PersonalRating | int? | 1–10, yönetici atar |
| IsUnmatched | bool | Ayrıştırılamayan dosya |
| ExtraType | int? | Trailer=1, BehindTheScenes=2, Deleted=3, Other=9; null = ana içerik |
| LockedFields | int | Bayraklar: Title, Overview, Year, Genres, People, Artwork, … (yeniden taramada ezilmez) |
| OriginalLanguage | TEXT(3)? | ISO 639-2/B (ADR-0033) |
| NfoModifiedAt | DateTime? | Son birleştirmede kullanılan NFO'nun değişiklik zamanı; NFO değişince yeniden birleştirilir |
| MetadataRefreshedAt | DateTime? | Son yerel metadata birleştirmesi; boşsa (6.5 öncesi kayıt) bir sonraki taramada birleştirilir |
| DateAdded | DateTime | "Son eklenenler" için |
| DateModified | DateTime | |
| DateTaken | DateTime? | Photo/Video için zaman çizelgesi anahtarı (yerel saat, ADR-0010) |
| PresentationKey | TEXT(200)? | Yeniden eşleştirme anahtarı (ör. `movie:başlık:yıl`, `series:ad`); aynı film/dizinin farklı dosyalarını tek öğede toplar |
| Version | int | Concurrency token |

Index'ler:

- IX (LibraryId, Kind, SortTitle) — kütüphane listeleme
- IX (LibraryId, Kind, DateAdded DESC) — son eklenenler
- IX (ParentId, IndexNumber) — sezon ve bölüm sıralama
- IX (SeriesId)
- IX (LibraryId, DateTaken) — fotoğraf zaman çizelgesi
- IX (LibraryId, PresentationKey)
- IX (IsUnmatched) WHERE IsUnmatched = 1 (filtered index)

Kind kuralları (Domain'de zorlanır):

| Kind | Parent | Dosya | Not |
|---|---|---|---|
| Movie | — | ≥1 (sürümler/parçalar) | |
| Series | — | 0 | |
| Season | Series | 0 | IndexNumber = sezon no (0 = özel bölümler; yayın tarihli bölümlerde yayın yılı). Adı boş olabilir; arayüz "N. Sezon" gösterir |
| Episode | Season | ≥1 | IndexNumber = bölüm no (çok bölümlü dosyada IndexNumberEnd) veya yalnızca PremiereDate (yayın tarihli). SeriesId = dizi. Adı boş olabilir; arayüz "N. Bölüm" gösterir. Aynı bölümün ikinci dosyası kopya sorunu olarak raporlanır |
| Video | — | 1 | Kişisel video, galeri videosu, eşleşmemiş |
| Photo | — | 1 | PhotoMetadata 1:1 |

Ekstralar ve fragmanlar: `Kind = Video`, `ParentId` = ilgili film veya dizi, `ExtraType` dolu. Ekstralar ana listelerde gösterilmez.

**MediaFile**

| Sütun | Tip | Not |
|---|---|---|
| Id | Guid | PK |
| MediaItemId | Guid | FK → MediaItem (Cascade) |
| LibraryFolderId | Guid | FK → LibraryFolder (Cascade) |
| RelativePath | TEXT(1024) | |
| SizeBytes | long | |
| ModifiedAt | DateTime | Dosya sistemi mtime (UTC) |
| Fingerprint | TEXT(32)? | Boyut + XxHash64 (ilk 1 MB + son 1 MB) (ADR-0018) |
| State | int | Present=1, Missing=2, Unreadable=3 |
| MissingSince | DateTime? | |
| VersionLabel | TEXT(50)? | "1080p", "4K", "Director's Cut" |
| PartNumber | int? | cd1/part1 |
| EmbeddedTitle / EmbeddedYear / EmbeddedGenres / EmbeddedOverview | TEXT(500)? / int? / TEXT(500)? / TEXT? | FFprobe kapsayıcı etiketleri (P0 §6 kaynak 3); birleştirme FFprobe'u yeniden çalıştırmadan yapılabilsin diye saklanır |
| Container | TEXT(30)? | FFprobe `format_name` |
| DurationTicks | long? | |
| Bitrate | int? | bps |
| ProbedAt | DateTime? | Null ise probe kuyrukta |
| ProbeError | TEXT? | |

- UX (LibraryFolderId, RelativePath COLLATE NOCASE)
- IX (MediaItemId, State) — "öğenin mevcut dosyası" alt sorguları (İB 6.9; tek sütunlu indeksle SQLite State indeksini seçiyordu)
- IX (Fingerprint) WHERE State = 2 — taşınan dosya eşleştirmesi
- IX (State)

**MediaStream** (FFprobe sonucu)

| Sütun | Tip | Not |
|---|---|---|
| Id | Guid | PK |
| MediaFileId | Guid | FK (Cascade) |
| StreamIndex | int | FFprobe akış indeksi |
| Type | int | Video=1, Audio=2, Subtitle=3, Attachment=4 |
| Codec | TEXT(30) | |
| Profile | TEXT(50)? | |
| Language | TEXT(3)? | ISO 639-2 |
| Title | TEXT(200)? | |
| IsDefault / IsForced | bool | |
| Width / Height | int? | Video |
| FrameRate | REAL? | Video |
| BitDepth | int? | Video |
| HdrFormat | int? | None=0, HDR10=1, HLG=2, DolbyVision=3 |
| Channels | int? | Ses |
| ChannelLayout | TEXT(30)? | Ses |
| Bitrate | int? | |
| IsImageSubtitle | bool | PGS/VobSub → burn-in gerektirir |
| IsAttachedPicture | bool | Gömülü kapak |

UX (MediaFileId, StreamIndex)

**ExternalSubtitle**

| Sütun | Tip | Not |
|---|---|---|
| Id | Guid | PK |
| MediaFileId | Guid | FK (Cascade) |
| RelativePath | TEXT(1024) | Aynı LibraryFolder'a göreli |
| Format | TEXT(10) | srt, ass, vtt, … |
| Language | TEXT(3)? | Dosya adından (`Film.tr.srt`) |
| IsForced / IsDefault / IsHearingImpaired | bool | Dosya adı bayraklarından (`forced`, `default`, `sdh`/`cc`/`hi`) |
| SizeBytes / ModifiedAt | long / DateTime | Değişiklik tespiti |

UX (MediaFileId, RelativePath COLLATE NOCASE)

Oynatıcı altyazı listesi = gömülü metin altyazıları + harici altyazılar + görüntü tabanlı gömülü altyazılar (burn-in uyarısıyla). Liste Application'da birleştirilir; her girdi `kaynak:id` biçiminde bir kimlik taşır.

**Chapter**: Id · MediaFileId FK (Cascade) · StartTicks · Title. IX (MediaFileId, StartTicks).

**MediaSegment** (intro/outro, elle işaretleme): Id · MediaFileId FK (Cascade) · Type (Intro=1, Outro=2, Recap=3) · StartTicks · EndTicks. UX (MediaFileId, Type).

**PhotoMetadata** (1:1, yalnızca Kind = Photo)

| Sütun | Tip | Not |
|---|---|---|
| MediaItemId | Guid | PK + FK → MediaItem (Cascade) |
| Width / Height | int | Yön düzeltmesi sonrası boyutlar |
| Orientation | int | EXIF 1–8 |
| TakenAtLocal | DateTime? | EXIF DateTimeOriginal (saat dilimsiz) |
| TakenAtSource | int | Exif=1, FileCreated=2, FileModified=3 |
| CameraMake / CameraModel / LensModel | TEXT? | |
| FocalLengthMm / Aperture / ExposureTime / Iso | REAL? / REAL? / TEXT? / int? | |
| Latitude / Longitude | REAL? | Saklanır, harita gösterilmez |
| Format | TEXT(10) | jpeg, png, webp, gif, heic(desteklenmiyor), … |
| IsSupported | bool | Thumbnail üretilebilir mi? |

IX (CameraModel)

### 3.4 Görseller

**Artwork**

| Sütun | Tip | Not |
|---|---|---|
| Id | Guid | PK |
| MediaItemId | Guid | FK → MediaItem (Cascade) |
| Type | int | Poster=1, Backdrop=2, Thumb=3 |
| Source | int | User=1, LocalFile=2, Embedded=3, VideoFrame=4, PhotoFile=5 |
| FrameTimeTicks | long? | Source = VideoFrame veya kullanıcının seçtiği kare |
| SourceRelativePath | TEXT? | LocalFile ise (klasöre göreli) |
| SourceModifiedAt | DateTime? | LocalFile ise kaynak dosyanın değişiklik zamanı; değişince yeniden üretilir (İB 6.6a) |
| CachePath | TEXT(300) | `Cache\` dizinine göreli |
| Width / Height | int | |
| Version | int | ETag ve URL'deki `?v=` |
| CreatedAt | DateTime | |

UX (MediaItemId, Type) — her öğede her türden tek aktif görsel. Bir öğe silindiğinde cache dosyaları bakım işi tarafından temizlenir (orphan tarama).

Kullanıcının yüklediği orijinal görseller `Uploads\artwork\{id}.{ext}` altında saklanır ve yedeğe dahildir. Üretilen görseller yalnızca `Cache\` altındadır.

### 3.5 Metadata

| Tablo | Sütunlar | Kısıtlar |
|---|---|---|
| **Genre** | Id, Name, NormalizedName | UX (NormalizedName) |
| **MediaItemGenre** | MediaItemId, GenreId | PK (ikisi); FK'ler Cascade; IX (GenreId) |
| **Tag** | Id, Name, NormalizedName | UX (NormalizedName) |
| **MediaItemTag** | MediaItemId, TagId | PK (ikisi); Cascade; IX (TagId) |
| **Person** | Id, Name, NormalizedName, SortName, ImagePath? | IX (NormalizedName) — aynı adlı farklı kişilere izin verilir |
| **MediaPerson** | Id, MediaItemId, PersonId, Role (Actor=1, Director=2, Writer=3, Producer=4, Other=9), CharacterName?, SortOrder | FK'ler Cascade; IX (PersonId); UX (MediaItemId, PersonId, Role, CharacterName) |
| **Collection** | Id, Name, NormalizedName, Overview?, CreatedAt | UX (NormalizedName) |
| **MediaItemCountry** | MediaItemId, Code (ISO 3166-1 alpha-2) | PK (ikisi); Cascade; IX (Code). ADR-0033 |
| **CollectionItem** | CollectionId, MediaItemId, SortOrder | PK (ikisi); Cascade |
| **ContentRating** | Id, Code (ör. "7+"), MinAge, SortOrder | UX (Code). Ayrı bir ad sütunu yoktur; kod evrenseldir ve arayüzde doğrudan gösterilir. Seed (`P5_4_Access`, sabit kimlikler): 0+, 7+, 13+, 16+, 18+ |

Hiçbir öğeye bağlı olmayan Person, Genre ve Tag kayıtları bakım işi tarafından temizlenir.

### 3.6 Kullanıcı etkinliği

**UserItemData** (ADR-0012)

| Sütun | Tip | Not |
|---|---|---|
| UserId | Guid | PK₁, FK → AspNetUsers (Cascade) |
| MediaItemId | Guid | PK₂, FK → MediaItem (Cascade) |
| PositionTicks | long | 0 = ilerleme yok |
| IsPlayed | bool | ≥%90 veya elle işaretleme |
| PlayCount | int | |
| LastPlayedAt | DateTime? | |
| IsFavorite | bool | |
| FavoriteAddedAt | DateTime? | Favori listesi sırası (İB 9.2) |
| InWatchlist | bool | |
| WatchlistAddedAt | DateTime? | |
| LastMediaFileId | Guid? | Son oynatılan sürüm (FK SetNull) |
| SelectedAudioStreamIndex / SelectedSubtitleKey | int? / TEXT? | Kullanıcının son seçimi |

Index'ler:

- IX (UserId, LastPlayedAt DESC) WHERE PositionTicks > 0 AND IsPlayed = 0 — **Devam Et**
- IX (UserId, FavoriteAddedAt) WHERE IsFavorite = 1 — Favoriler (İB 9.2)
- IX (UserId, WatchlistAddedAt) WHERE InWatchlist = 1 — İzleme listesi
- IX (UserId, LastPlayedAt DESC) WHERE LastPlayedAt IS NOT NULL — İzleme geçmişi (İB 9.2)

**PlaybackSession** — izleme geçmişi ve aktif yayınlar

| Sütun | Tip | Not |
|---|---|---|
| Id | Guid | PK |
| UserId | Guid | FK (Cascade) |
| MediaItemId | Guid | FK → MediaItem (Cascade) |
| MediaFileId | Guid? | FK (SetNull) |
| DeviceId | Guid? | FK → UserDevice (SetNull) |
| PlayMethod | int | DirectPlay=1, DirectStream=2, Transcode=3 |
| DecisionReasons | TEXT? | JSON |
| Encoder | TEXT(20)? | libx264 / h264_nvenc |
| StartedAt / LastHeartbeatAt / EndedAt | DateTime / DateTime / DateTime? | |
| StartPositionTicks / EndPositionTicks | long | |

- IX (UserId, StartedAt DESC) — izleme geçmişi
- IX (EndedAt) WHERE EndedAt IS NULL — aktif yayınlar

Saklama süresi: 365 gün (ayarlanabilir). Daha eskiler bakım işi tarafından silinir; UserItemData etkilenmez.

### 3.7 Sistem

**BackgroundJob** (ADR-0016)

| Sütun | Tip | Not |
|---|---|---|
| Id | Guid | PK |
| Kind | int | LibraryScan, FolderScan, Probe, Artwork, PhotoExif, PhotoThumb, Maintenance, Backup, … |
| Status | int | Queued=1, Running=2, Succeeded=3, Failed=4, Cancelled=5, Interrupted=6 |
| Priority | int | High=1, Normal=2, Low=3 |
| TargetId | Guid? | Kütüphane, klasör veya dosya ID'si |
| PayloadJson | TEXT? | |
| ParentJobId | Guid? | FK → BackgroundJob (Cascade); tarama → alt işler |
| Progress | REAL | 0–1 |
| ProgressText | TEXT? | Dile bağımsız mesaj: `Tür;arg1;arg2` (ör. `ScanProgress;120;4`, ADR-0031). Metin saklanmaz; arayüz `EnumText` ile biçimler. Ayrıştırılamayan eski değerler gösterilmez |
| Attempt / MaxAttempts | int | |
| CreatedAt / StartedAt / CompletedAt | DateTime / DateTime? / DateTime? | |
| Error | TEXT? | Teknik hata özeti (istisna mesajı); kütüphane sayfasında olduğu gibi gösterilir (kullanıcı kararı, ADR-0031), ayrıntı logda |
| RequestedByUserId | Guid? | FK (SetNull) |

- IX (Status, Priority, CreatedAt)
- IX (Kind, TargetId) — aynı hedef için çift iş oluşmasını engellemek için kontrol
- IX (ParentJobId)

Probe ve Artwork gibi dosya bazlı çok sayıdaki küçük iş için ayrı satır **açılmaz**. Bu işler `MediaFile.ProbedAt IS NULL` ve eksik `Artwork` sorgularından türetilir; tabloda yalnızca bunları yürüten toplu iş (batch job) görünür. Böylece 100.000 fotoğraflık taramada tablo şişmez.

**ScanIssue**: Id · JobId? FK (Cascade; doğrudan çağrılan taramalarda boş) · LibraryFolderId FK (Cascade) · RelativePath? · Severity (Info=1, Warning=2, Error=3) · Code (AccessDenied=1, InvalidPath=2, Duplicate=3, ExtraWithoutOwner=4, OrphanSubtitle=5, Unreadable=6) · Detail? (≤500, teknik ayrıntı; arayüz metni koddan üretilir) · CreatedAt. IX (LibraryFolderId, CreatedAt), IX (JobId). Her tarama, taradığı klasörlerin önceki sorunlarını silip güncel durumu yazar.

**ServerSetting**: Key TEXT(100) PK · ValueJson TEXT · UpdatedAt · UpdatedByUserId? · Version. Kurulum anahtarları (İB 5.2): `Setup.CompletedAt` (varlığı kurulumun tamamlandığını gösterir) ve `Localization.DefaultCulture`. Ayarlar bölümler halinde (`Playback`, `Transcoding`, `Artwork`, `Security`, `Scan`, `Setup`) JSON olarak saklanır ve Application'daki tipli modellere bağlanır. `appsettings.json` yalnızca başlangıç ayarlarını tutar (veri dizini, port, FFmpeg yolu, log seviyesi).

**AuditLog**

| Sütun | Tip | Not |
|---|---|---|
| Id | Guid | PK |
| Timestamp | DateTime | |
| UserId | Guid? | FK (SetNull); CLI işlemlerinde null + `Actor = Cli` |
| Actor | int | User=1, System=2, Cli=3 |
| Action | TEXT(100) | ör. `user.password.reset`, `auth.login.failed`, `library.deleted` |
| TargetType / TargetId | TEXT(50)? / TEXT(64)? | |
| IpAddress | TEXT(45)? | |
| DetailsJson | TEXT? | Hassas veri içermez |

IX (Timestamp DESC) · IX (UserId, Timestamp DESC) · IX (Action). Saklama süresi: 2 yıl (ayarlanabilir).

**Notification**: Id · UserId FK (Cascade) · Type · MessageKey (resx anahtarı) · ArgsJson · LinkUrl? · CreatedAt · ReadAt?. IX (UserId, ReadAt, CreatedAt DESC). Metin, okunduğu anda kullanıcının diline göre üretilir.

**BackupRecord**: Id · CreatedAt · Kind (Manual, Scheduled, PreMigration, PreUpdate, PreRestore) · FilePath · SizeBytes · Status (Succeeded, Failed, Verified) · VerifiedAt? · Error? · CreatedByUserId? (SetNull) · HasPortableKey (İB 10.4, ADR-0035). Saklama politikasıyla silinen yedeğin kaydı da silinir. Index: (CreatedAt DESC).

**search_index** (FTS5 sanal tablosu, migration'da ham SQL ile oluşturulur, ADR-0021)

```sql
CREATE VIRTUAL TABLE search_index USING fts5(
  item_id UNINDEXED, kind UNINDEXED, library_id UNINDEXED, text,
  tokenize = 'unicode61 remove_diacritics 2'
);
```

---

## 4. Silme davranışları özeti

| Silinen | Sonuç |
|---|---|
| MediaLibrary | LibraryFolder, MediaItem (→ MediaFile, MediaStream, Artwork, UserItemData, …), UserLibraryAccess **cascade**. Diskteki medya dosyalarına dokunulmaz; cache dosyaları bakım işiyle temizlenir |
| LibraryFolder (klasör çıkarma) | O klasördeki MediaFile'lar cascade. Dosyası kalmayan MediaItem'lar Application servisinde aynı transaction içinde silinir (Series/Season için alt öğe kalmadıysa) |
| Dosya diskten kayboldu | **Silinmez:** `State = Missing`. 30 gün sonra (`MediaManager:Scanning:MissingRetentionDays`) günlük bakım işi siler; dosyası kalmayan öğe de silinir (İB 6.3b). Bu arada geri gelirse veya taşınırsa kullanıcı verisi korunur |
| Klasör çevrimdışı | Hiçbir şey silinmez, durum değişikliği hariç hiçbir kayıt değişmez |
| Kullanıcı | UserItemData, UserSession, UserDevice, Notification, UserLibraryAccess, PlaybackSession cascade. AuditLog ve BackgroundJob'daki kullanıcı referansları **SetNull**. Yönettiği kullanıcıların `ManagedByUserId` değeri SetNull. Son SuperAdmin silinemez (Application kuralı) |
| MediaItem (Series) | Season → Episode → dosyalar cascade (ParentId zinciri) |
| ContentRating | Öğe ve kütüphanelerde SetNull |

SQLite'ta `ON DELETE CASCADE` ancak `PRAGMA foreign_keys=ON` ile çalışır; bu ayar her bağlantıda açılır (Architecture §6.9).

---

## 5. Kritik sorgular ve index karşılığı

| Ekran / işlem | Sorgu özeti | Kullanılan index |
|---|---|---|
| Devam Et | UserItemData (user, Position>0, !IsPlayed) ⋈ AccessibleItems, LastPlayedAt DESC, 20 kayıt | UserItemData kısmi index |
| Sıradaki bölüm | Son izlenen bölümün SeriesId'si → aynı dizide IsPlayed=0 olan ilk bölüm (sezon, bölüm sırasıyla; özel bölümler hariç; yarıda kalan bölüm "Devam Et"te olduğu için "Sıradaki"de gösterilmez — İB 6.4b) | (SeriesId), (ParentId, IndexNumber) |
| Kütüphane listesi | Library + Kind, SortTitle, sayfalı (keyset pagination) | (LibraryId, Kind, SortTitle) |
| Son eklenenler | Library + Kind, DateAdded DESC | (LibraryId, Kind, DateAdded) |
| Fotoğraf zaman çizelgesi | Library, DateTaken DESC, keyset | (LibraryId, DateTaken) |
| Tarama diff'i | Klasördeki tüm MediaFile'lar (RelativePath, Size, ModifiedAt) | UX (LibraryFolderId, RelativePath) |
| Taşınan dosya eşleştirme | Missing durumundaki dosyalarda Fingerprint = ? | Kısmi IX (Fingerprint) |
| Aktif yayınlar | PlaybackSession, EndedAt IS NULL | Kısmi IX |
| Arama | FTS5 MATCH → item_id listesi ⋈ AccessibleItems | FTS5 |

Büyük listelerde **keyset pagination** kullanılır (`WHERE (SortTitle, Id) > (@last, @lastId)`); `OFFSET` kullanılmaz.

---

## 6. Migration ve seed

- İlk migration: Identity, tüm tablolar, FTS5 tablosu (ham SQL), `MM_TR` collation'a bağlı index'ler.
- **Collation notu:** `COLLATE MM_TR` kullanan index'lerin oluşturulabilmesi ve kullanılabilmesi için collation'ın her bağlantıda kayıtlı olması gerekir. Bu yüzden harici araçlarla (ör. DB Browser for SQLite) `SortTitle` sıralaması yapılamaz; bu bilinen bir sınırlamadır.
- Seed verileri: roller (SuperAdmin, Admin, FamilyAdmin, User, Child), ContentRating varsayılanları, varsayılan ServerSetting bölümleri.
- Uygulama başlarken bekleyen migration varsa önce `PreMigration` backup alınır, sonra migration uygulanır (Architecture §7).

---

## 7. Tahmini boyut (hedef ölçek)

| Kayıt | Adet | Not |
|---|---|---|
| MediaItem | ~170.000 | 10.000 film + ~2.000 sezon + 50.000 bölüm + 100.000 fotoğraf + diğer |
| MediaFile | ~165.000 | |
| MediaStream | ~400.000 | Video başına ortalama 5 akış |
| Artwork | ~200.000 | |
| UserItemData | ~200.000 | 10 kullanıcı |

Beklenen veritabanı boyutu 300–500 MB. Görsel cache tahmini 15–25 GB (fotoğraf önizlemeleri baskın) → `Cache\` dizini C: diskinde.
