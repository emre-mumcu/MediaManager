# ADR-0006: v1'de NVIDIA NVENC encoder desteği

- **Durum:** Kabul edildi
- **Tarih:** 2026-11-29

## Bağlam
Donanım hızlandırma ilk planda v1 sonrasına bırakılmıştı. 4K/HEVC içeriği yazılımla (libx264) transcode etmek çok yüksek CPU gerektirir. Sunucu makinesinde NVIDIA RTX 5070 var; kurulu FFmpeg 9.0.2 build'inde `h264_nvenc`, `hevc_nvenc` ve `av1_nvenc` encoder'ları mevcut.

## Karar
Encoder seçimi soyutlanır. v1'de iki encoder desteklenir:
- **libx264:** Her zaman kullanılabilen yedek.
- **h264_nvenc:** Başlangıçta ve ayarlarda kullanılabilirliği test edilir; kullanılamıyorsa otomatik olarak libx264'e düşülür.

Intel Quick Sync ve AMD AMF aynı soyutlamaya sonradan eklenebilir.

## Alternatifler
- **Yalnızca libx264:** 4K içerikte pratik değil; reddedildi.
- **HEVC/AV1 çıkışı:** Tarayıcı uyumluluğu nedeniyle v1'de H.264 çıkış tercih edildi.

## Sonuçlar
- Phase 7'de NVENC ile libx264 arasında kalite ve hız karşılaştırması yapılır.
- NVENC oturum sınırı ve sürücü sürümü gereksinimleri `docs/Transcoding.md` dosyasında belgelenir.
