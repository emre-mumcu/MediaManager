# ADR-0015: Merkezi erişim kontrolü

- **Durum:** Kabul edildi · **Tarih:** 2026-11-29

## Karar
Application'da tek bir sorgu bileşimi bulunur: `AccessibleItems(UserAccessContext)`. Kütüphane erişimi ve ebeveyn filtresi burada uygulanır. Listeleme, arama, detay, görsel, altyazı, streaming ve HLS dahil kullanıcıya veri döndüren her sorgu bununla başlar. EF global query filter kullanılmaz, çünkü arka plan işleri filtresiz çalışmalıdır.

## Zorlama
Web.Tests, `EndpointDataSource` üzerinden bütün endpoint'leri listeler ve her birini "erişimi olmayan kullanıcı" ile "yaş sınırlı Child" senaryolarında çağırır. Teste dahil edilmeyen yeni bir endpoint testi başarısız kılar.

## Sonuçlar
Yetki kontrolünü unutmak yapısal olarak zorlaşır.
