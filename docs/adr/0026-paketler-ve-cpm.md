# ADR-0026: Paket seçimi ve Central Package Management

- **Durum:** Kabul edildi · **Tarih:** 2026-11-29

## Karar
Paket sürümleri `Directory.Packages.props` dosyasında tek yerden yönetilir. Başlangıç listesi ve sürümleri: [Architecture.md §10](../Architecture.md). Lisanslar Phase 2'de paket meta verisinden doğrulanır ve `docs/Third-Party-Licenses.md` dosyasına yazılır.

Bilinçli olarak eklenmeyenler: MediatR, AutoMapper, FluentAssertions, Moq, FluentValidation, Mapperly, Hangfire, Quartz, ImageSharp, SignalR JS istemcisi.

## Sonuçlar
Yeni bir paket eklemek için gerekçe ve lisans kontrolü gerekir; çalışma zamanında ağ erişimi isteyen paketler kullanılmaz (ADR-0003).
