# ADR-0021: Türkçe/Almanca duyarlı arama ve sıralama

- **Durum:** Kabul edildi · **Tarih:** 2026-11-29

## Bağlam
SQLite'ın `NOCASE` collation'ı yalnızca ASCII'de çalışır. FTS5 `unicode61` tokenizer'ı "ı" ile "i" harflerini eşlemez.

## Karar
- **Arama:** `TextFolding.Fold` (Domain/Common; İB 3.1'de eklendi, kütüphane adı benzersizliği için de kullanılır) önce i ailesini kültürden bağımsız tek harfe indirger, küçük harfe çevirir, sonra ı/İ/I → i, ş → s, ğ → g, ç → c, ö → o, ü → u, ß → ss katlaması uygular ve aksanları kaldırır. FTS5 `search_index` tablosunun `text` sütunu ve arama sorgusu aynı katlamadan geçer; önek araması yapılır.
- **Sıralama:** `SortTitle` sütunları özel `MM_TR` collation'ını kullanır. Bu collation her bağlantıda `CreateCollation` ile kaydedilir (tr-TR, `IgnoreCase`).

## Sonuçlar
- "ışık" araması "Işık", "isik" ve "IŞIK" sonuçlarını bulur.
- Harici SQLite araçlarında `MM_TR` collation'ı bulunmadığı için bu sütunlarda sıralama yapılamaz (bilinen sınırlama).
