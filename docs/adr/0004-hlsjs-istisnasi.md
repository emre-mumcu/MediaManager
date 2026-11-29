# ADR-0004: Video oynatıcı için hls.js istisnası

- **Durum:** Kabul edildi
- **Tarih:** 2026-11-29

## Bağlam
Frontend kuralları yalnızca vanilla JavaScript'e izin verir. Transcoding veya remux edilen akışlarda ileri-geri sarma HLS gerektirir ve HLS'nin yerel desteği tarayıcıya göre değişir. HLS istemcisini sıfırdan yazmak büyük ve hataya açık bir iştir.

## Karar
Video oynatıcıda HLS'yi yerel desteklemeyen tarayıcılar için **hls.js** kullanılır. Kütüphane depoda yerel dosya olarak tutulur ve uygulamayla birlikte sunulur (CDN yok, ADR-0003).

## Alternatifler
- **HLS istemcisini vanilla JS ile yazmak:** Maliyet ve risk nedeniyle reddedildi.
- **Yalnızca progressive MP4 akışı:** Transcoding sırasında sarma desteklenemez; reddedildi.

## Sonuçlar
- hls.js yalnızca oynatıcı sayfasında yüklenir.
- Lisansı (Apache-2.0) `docs/Third-Party-Licenses.md` dosyasına işlenir.
