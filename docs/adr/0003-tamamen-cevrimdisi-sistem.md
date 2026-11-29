# ADR-0003: Tamamen çevrimdışı ve izole sistem

- **Durum:** Kabul edildi
- **Tarih:** 2026-11-29

## Bağlam
Uygulama yalnızca ev içinde, kullanıcının kendisi ve ailesi tarafından kullanılacak. Videolar kişisel izleme amaçlıdır. Kullanıcı, sistemin internetten hiçbir veri çekmemesini ve tamamen kapalı olmasını istedi.

## Karar
- Çalışan uygulama internete hiçbir istek göndermez: metadata servisi (TMDB, TVDB, OMDb, OpenSubtitles), CDN, web font, harita, telemetri, güncelleme kontrolü ve e-posta yoktur.
- Bu servisler için sağlayıcı/eklenti altyapısı da kurulmaz.
- Metadata kaynakları: kullanıcı düzenlemeleri > yerel NFO > gömülü etiketler > dosya adı ve klasör yapısı. Fotoğraflarda EXIF.
- Kapak ve backdrop görselleri: kullanıcı görseli > klasördeki yerel görsel > gömülü kapak > videodan alınan kare (varsayılan 1. dakika; 2 dakikadan kısa videolarda sürenin %10'u; siyah/tek renkli kareler atlanır).
- Bütün statik kaynaklar yerel olarak sunulur; CSP yalnızca `self` kaynaklara izin verir.
- Geliştirme sırasında NuGet paket indirme bu kuralın dışındadır.

## Alternatifler
- **TMDB gibi isteğe bağlı bir sağlayıcı:** Kullanıcı kararıyla reddedildi.

## Sonuçlar
- Oyuncu, tür ve açıklama gibi zengin bilgiler yalnızca elle veya NFO ile girilir; toplu düzenleme bu yüzden önemlidir.
- Kare seçme algoritmasının kalitesi kullanıcı deneyimini doğrudan etkiler; Phase 3'te erken doğrulanır.
- E-posta olmadığı için parola sıfırlama admin üzerinden veya `reset-admin` komutuyla yapılır.
- Phase 11'de uygulamanın dışarıya hiçbir ağ isteği göndermediği doğrulanır.
