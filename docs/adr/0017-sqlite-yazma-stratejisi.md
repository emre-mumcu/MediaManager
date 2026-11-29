# ADR-0017: SQLite yazma stratejisi

- **Durum:** Kabul edildi · **Tarih:** 2026-11-29

## Karar
- Her bağlantıda: `journal_mode=WAL`, `busy_timeout=5000`, `foreign_keys=ON`, `synchronous=NORMAL`.
- Arka plan toplu yazmaları `IDbWriteGate` (`SemaphoreSlim(1)`) üzerinden sırayla yapılır; 500 kayıtlık kısa transaction'lar kullanılır.
- Web isteklerinin küçük yazmaları (ilerleme, favori) kapıdan geçmez; `busy_timeout` bunlar için yeterlidir.
- Bakım: günlük `PRAGMA optimize`, haftalık `wal_checkpoint(TRUNCATE)`.

## Sonuçlar
Tek yazıcı sınırında uzun yazma kilitleri oluşmaz, okuma işlemleri WAL sayesinde engellenmez.
