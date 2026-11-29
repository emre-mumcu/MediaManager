# ADR-0001: UI için tek model olarak Blazor Web App

- **Durum:** Kabul edildi
- **Tarih:** 2026-11-29

## Bağlam
İlk gereksinimler MVC, Razor Pages ve Blazor Interactive Server'ın birlikte kullanılmasını öngörüyordu. Üç teknoloji iki ayrı layout (`_Layout.cshtml` ve `MainLayout.razor`), iki ayrı yönlendirme sistemi ve tema, navigasyon ve yetkilendirme davranışının iki kez yazılması anlamına gelir.

## Karar
UI yalnızca Blazor Web App ile yazılır. Varsayılan render modu Static SSR'dır; Interactive Server yalnızca canlı veri ve etkileşim gereken bileşenlerde kullanılır. Identity ekranları Blazor bileşenleridir. HTTP API, streaming ve görsel uçları API Controller veya Minimal API ile sunulur.

## Alternatifler
- **MVC + Razor Pages + Blazor:** Çift layout ve tutarsızlık riski nedeniyle reddedildi.
- **Tamamen Interactive Server:** Her sayfa için kalıcı bağlantı; mobilde kopma ve sunucu belleği maliyeti nedeniyle reddedildi.

## Sonuçlar
- Tek layout, tek tema geçişi, tek yönlendirme.
- Video oynatıcı JavaScript tarafında çalışır; Blazor circuit'inin kopması oynatmayı etkilememelidir.
- Bootstrap JS bileşenleri ile Blazor DOM yönetiminin birlikte çalışması Tur 2'de tasarlanır.
