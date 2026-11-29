# ADR-0008: Use case'ler basit Application servisleri

- **Durum:** Kabul edildi · **Tarih:** 2026-11-29

## Bağlam
CQRS/mediator kütüphaneleri (MediatR ticari lisansa geçti) ve handler zincirleri ek dolaylılık getirir.

## Karar
Her özellik klasöründe görev odaklı servis sınıfları bulunur (ör. `LibraryService`, `PlaybackDecisionService`). Okuma ve yazma metotları gerektiğinde ayrı sınıflara bölünür (`MediaQueryService`, `MetadataEditService`). Interface yalnızca birden fazla uygulama veya test ihtiyacı olduğunda tanımlanır.

## Sonuçlar
- Çağrı zinciri doğrudan ve okunabilir.
- Loglama, validasyon ve transaction gibi kesişen kaygılar servis içinde veya middleware'de açıkça yazılır.
