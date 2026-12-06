# ADR-0034: Sunucu ayarları veritabanı yapılandırma kaynağıyla uygulanır

- **Durum:** Kabul edildi · **Tarih:** 2026-12-06 (İB 10.2)

## Bağlam
Oynatma eşikleri, transcoding sınırları, kapak karesi ve tarama ayarları `IOptions<T>` ile appsettings'ten okunuyordu. Yönetim ekranından değiştirilen değerlerin yeniden başlatma gerekmeden geçerli olması ve kalıcı olması gerekiyor (P0 §13). Database-Design §3.7, ayarların `ServerSetting` tablosunda bölüm bölüm JSON olarak saklanmasını öngörüyor.

## Karar
- Her ayar bölümü bir `ServerSetting` satırıdır. Anahtar, yapılandırma bölümünün adıdır (ör. `MediaManager:Playback`). Değer, yalnızca arayüzden düzenlenen alanları içeren JSON nesnesidir.
- `DatabaseSettingsSource` bu satırları yapılandırmaya ekler. Kaynak en son eklenir: arayüzden kaydedilen değer appsettings ve ortam değişkenlerini ezer. Veritabanı veya tablo yoksa (ilk açılış) boş döner.
- Kayıttan sonra kaynak yeniden yüklenir. Bu ayarları okuyan servisler `IOptionsMonitor<T>.CurrentValue` kullanır; yeni değer bir sonraki işlemde geçerli olur. Açılışta bir kez okunan arka plan tarama ve klasör izleme ayarları yeniden başlatmada uygulanır (ekranda belirtilir).
- Doğrulama Application'daki `EditableSettings.Validate` içindedir. Kayıt `SettingsService` üzerinden yapılır ve `settings.server.changed` audit kaydı yazar.
- Başlangıç ayarları (veri dizini, port, FFmpeg yolu, log) bu mekanizmaya girmez.

## Alternatifler
- Değişikliği `appsettings.Local.json` dosyasına yazmak: dosya izleme ile yeniden yüklenir, ama yedek, eşzamanlılık ve audit için veritabanı daha uygun.
- Servislerin ayarı doğrudan veritabanından okuması: her tüketiciye veritabanı bağımlılığı ekler ve appsettings varsayılanlarıyla birleştirme mantığı tekrarlanır.

## Sonuçlar
- Ayarlar veritabanı yedeğine dahildir.
- Testler sabit değerli bir izleyici kullanır (`TestOptions.Monitor`).
