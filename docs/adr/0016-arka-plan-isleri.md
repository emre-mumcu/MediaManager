# ADR-0016: Arka plan işleri — Channels + kalıcı iş tablosu

- **Durum:** Kabul edildi · **Tarih:** 2026-11-29

## Karar
- Öncelikli `System.Threading.Channels` kuyrukları ve `BackgroundService` worker'ları kullanılır. Paralellik iş türüne göre yapılandırılabilir.
- Üst düzey işler (tarama, bakım, backup, toplu probe ve görsel üretimi) `BackgroundJob` tablosunda izlenir. Dosya başına küçük işler tabloya yazılmaz; veri durumundan türetilir (ör. `ProbedAt IS NULL`).
- Restart sonrası `Running` durumundaki işler `Interrupted` olarak işaretlenir ve idempotent oldukları için yeniden kuyruğa alınır.
- En fazla 3 deneme, üstel bekleme.

## Alternatifler
- **Hangfire / Quartz:** Ek bağımlılık ve ek tablolar gerektirir; ihtiyaç karşılanıyor, reddedildi.

## Sonuçlar
İş kuyruğu bellektedir; kalıcılık "işin hedef verisi" üzerinden sağlanır.
