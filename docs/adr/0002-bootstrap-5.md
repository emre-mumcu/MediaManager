# ADR-0002: Frontend çatısı olarak Bootstrap 5

- **Durum:** Kabul edildi
- **Tarih:** 2026-11-29

## Bağlam
İlk gereksinim Bootstrap 6'yı öngörüyordu. Kasım 2026 itibarıyla Bootstrap 6 yalnızca alpha aşamasındadır (6.0.0-alpha1, Ekim 2026); beta veya kararlı sürüm yoktur. Alpha sürümler arasında Sass değişkenleri ve bileşenler değişebilir.

## Karar
Bootstrap **5.3.x** (en güncel kararlı sürüm) kullanılır. Sürüm Phase 2'de sabitlenir. Sass kaynakları depoya kopyalanır (Node.js kullanılmaz) ve NuGet tabanlı bir Sass derleyiciyle derlenir. Dark/light tema Bootstrap 5.3 renk modu (`data-bs-theme`) ile yapılır. İkonlar için yerel Bootstrap Icons kullanılır.

## Alternatifler
- **Bootstrap 6 alpha:** Üretim kararlılığı yok; kullanıcı kararıyla reddedildi.
- **CDN üzerinden Bootstrap:** Çevrimdışı çalışma ilkesine aykırı (ADR-0003).

## Sonuçlar
- Kararlı, belgelenmiş bir temel.
- Bootstrap 5.3 Sass kaynakları güncel Dart Sass sürümlerinde deprecation uyarıları üretebilir; bu uyarılar yalnızca tema derlemesinde kapsam dışı tutulur.
- İleride Bootstrap 6'ya geçiş, özelleştirmelerin tek tema katmanında tutulmasıyla kolaylaştırılır. Geçiş ancak kullanıcının açık kararıyla yapılır.
