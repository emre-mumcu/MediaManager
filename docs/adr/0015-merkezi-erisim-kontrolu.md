# ADR-0015: Merkezi erişim kontrolü

- **Durum:** Kabul edildi · **Tarih:** 2026-11-29

## Karar
Application'da tek bir sorgu bileşimi bulunur: `AccessibleItems(UserAccessContext)`. Kütüphane erişimi ve ebeveyn filtresi burada uygulanır. Listeleme, arama, detay, görsel, altyazı, streaming ve HLS dahil kullanıcıya veri döndüren her sorgu bununla başlar. EF global query filter kullanılmaz, çünkü arka plan işleri filtresiz çalışmalıdır.

## Zorlama
Web.Tests, `EndpointDataSource` üzerinden bütün endpoint'leri listeler ve her birini "erişimi olmayan kullanıcı" ile "yaş sınırlı Child" senaryolarında çağırır. Teste dahil edilmeyen yeni bir endpoint testi başarısız kılar.

## Sonuçlar
Yetki kontrolünü unutmak yapısal olarak zorlaşır.

## Uygulama (İB 5.4, 2026-11-30)
- Giriş noktası `MediaManager.Application.Security.MediaAccess` sınıfıdır:
  - `ItemsAsync` (`AccessibleItems` karşılığı) ve `LibrariesAsync`; `GetContextAsync` `UserAccessContext` döndürür.
  - Bağlam kullanıcı başına 60 sn `IMemoryCache`'te tutulur; hesap yok veya pasifse hiçbir içerik görünmez.
- SuperAdmin ve Admin bütün kütüphanelere erişir ve onları yönetir; ebeveyn filtresi onlara uygulanmaz. Diğer roller yalnızca `UserLibraryAccess` kayıtlarındaki kütüphaneleri görür.
- Ebeveyn filtresi: öğenin yaş sınırı yoksa kütüphanenin varsayılanı geçerlidir. İkisi de yoksa öğe "derecelendirilmemiş" sayılır ve `HideUnratedContent` açıksa gizlenir.
- Erişilemeyen öğe, dosya veya görsel "yok" sayılır (404). Var olup olmadığı sızdırılmaz.
- Rol tabanlı tek policy `Administrator`'dır (`/health`). İçerik erişimi sorgu düzeyinde olduğu için resource handler gerekmedi.
- Zorlama (`AccessControlTests`):
  - Anonim erişime açık rotalar sabit bir listeyle karşılaştırılır.
  - Korumalı her rota oturumsuz çağrılır ve reddedildiği doğrulanır.
  - Kimlik (`:guid`) alan her rota içerik rotaları listesinde olmalıdır. Bu rotalar erişimi olmayan kullanıcı ve yaş sınırlı Child ile çağrılır.
  - Yeni bir açık veya kimlikli rota bu listelere eklenmeden test geçmez.
