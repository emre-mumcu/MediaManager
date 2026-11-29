# ADR-0022: Bootstrap JS ile Blazor'ın birlikte çalışması

- **Durum:** Kabul edildi · **Tarih:** 2026-11-29

## Karar
- Static SSR sayfalarında Bootstrap bileşenleri yalnızca `data-bs-*` öznitelikleriyle (event delegation) kullanılır: modal, dropdown, collapse, offcanvas.
- JS ile başlatılması gereken bileşenler (tooltip, popover) kullanılmaz.
- Interactive Server bileşenlerinde modal, toast ve dropdown durumu Blazor tarafından yönetilir; yalnızca Bootstrap CSS sınıfları kullanılır, Bootstrap JS çağrılmaz.
- Tema başlatma script'i (`theme-init.js`) `<head>` içinde senkron yüklenir (inline script yok).

## Sonuçlar
DOM'u Blazor ile Bootstrap JS aynı anda değiştirmez; enhanced navigation ile uyumludur.
