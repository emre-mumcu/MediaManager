# ADR-0019: HLS transcoding oturumları ve Windows Job Object

- **Durum:** Kabul edildi · **Tarih:** 2026-11-29

## Karar
- DirectStream ve Transcode, HLS (fMP4 segment, 6 sn) oturumlarıdır: `Transcoding\{sessionId}\`. Sarma üretilmiş aralığın dışındaysa FFmpeg yeni `-ss` ve `-start_number` ile yeniden başlatılır.
- Heartbeat 10 saniyede bir gelir; 60 saniye sinyal yoksa oturum kapatılır ve temizlenir.
- Eşzamanlılık `SemaphoreSlim(MaxTranscodes)` ile sınırlanır; oturum öncesinde boş disk alanı kontrol edilir.
- Bütün FFmpeg alt süreçleri `JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE` bayraklı bir Windows Job Object'e atanır.

## Sonuçlar
- Sunucu süreci çökerse FFmpeg süreçleri işletim sistemi tarafından sonlandırılır.
- Başlangıçta `Transcoding\` dizini temizlenir.
