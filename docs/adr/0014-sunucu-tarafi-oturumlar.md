# ADR-0014: Sunucu tarafı oturum kaydı

- **Durum:** Kabul edildi · **Tarih:** 2026-11-29

## Bağlam
Yalnızca cookie ile kimlik doğrulamada tek bir oturumu sonlandırmak mümkün değildir; security stamp tüm oturumları düşürür.

## Karar
Her girişte bir `UserSession` satırı oluşturulur ve oturum ID'si cookie'ye `sid` claim'i olarak eklenir. `OnValidatePrincipal` olayında oturumun geçerliliği kontrol edilir (sonuç 60 saniye bellekte tutulur). `LastSeenAt` en fazla 5 dakikada bir güncellenir.

## Sonuçlar
- "Aktif oturumlar" sayfası ve tek bir oturumu sonlandırma mümkündür.
- Oturum iptali en geç 60 saniye içinde etkili olur.
