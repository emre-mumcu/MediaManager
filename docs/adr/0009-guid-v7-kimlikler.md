# ADR-0009: GUID v7 kimlikler

- **Durum:** Kabul edildi · **Tarih:** 2026-11-29

## Karar
Bütün entity'ler (Identity dahil) `Guid` anahtar kullanır ve değerler `Guid.CreateVersion7()` ile üretilir. SQLite'ta TEXT olarak saklanır.

## Gerekçe
- Zamana göre sıralanabilir; index'lerde rastgele GUID kadar dağınık değildir.
- URL'lerde tahmin edilemez (yetkilendirme yine zorunludur, ama ek bir katman sağlar).
- Backup/restore ve gelecekteki veritabanı geçişlerinde çakışma olmaz.

## Alternatifler
- **int otomatik artan:** Daha küçük, ama sıralı ve tahmin edilebilir; reddedildi.

## Sonuçlar
- TEXT GUID, int'e göre daha fazla yer kaplar (hedef ölçekte ihmal edilebilir).
