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

## Güncelleme (İB 7.4, 2026-12-02, kullanıcı onayladı) — sarmada yeni oturum, istemci tarafı zaman kayması

- **Değişiklik:** Sarma üretilmiş aralığın dışındaysa aynı oturumda `-start_number` ile yeniden başlatma yerine oynatıcı **yeni oturum** ister (`POST /api/playback/{id}/start`, `StartSeconds`, `ReplacesSessionId`); eski oturum kapatılır. Oturum `-ss` ile istenen konumdan başlar, HLS listesi o konumdan sıfırdan sayılır; oynatıcı ekranda `başlangıç + currentTime` gösterir, ilerleme raporu, altyazı cue'ları ve bölüm işaretleri bu kaymayla hesaplanır.
- **Gerekçe:** DirectStream'de video kopyalanır; segmentler kaynağın anahtar karelerinde kesilir, sabit 6 sn ızgara ve `-start_number` ile hizalı yeniden başlatma mümkün değildir (zaman damgaları kayar). Yeni oturum + istemci kayması kopyalamada da dönüştürmede de aynı şekilde çalışır.
- **Alternatifler:** Sunucuda önceden hesaplanmış VOD listesi ve anahtar kare çıkarımı (Jellyfin yaklaşımı): daha karmaşık, dosya başına anahtar kare taraması gerektirir; v1 için reddedildi.
- **Diğer ayrıntılar:** liste türü EVENT, `temp_file` (yarım segment sunulmaz), FFmpeg oturum dizininde çalışır (`init.mp4` çalışma dizinine yazılır). Kullanıcı başına en fazla 2 oturum (en eskisi kapanır), sunucuda en fazla 6 (`MediaManager:Streaming`). Heartbeat ayrıca `POST /api/hls/{id}/ping`; sekme kapanınca `stop`.
