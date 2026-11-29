# ADR-0023: Gerçek zamanlı bildirimler Blazor circuit'i üzerinden

- **Durum:** Kabul edildi · **Tarih:** 2026-11-29

## Bağlam
P0, tarama ve transcoding ilerlemesi ile bildirimler için SignalR istiyor. Blazor Interactive Server zaten SignalR bağlantısı üzerinde çalışır.

## Karar
Gerçek zamanlı güncellemeler, Interactive Server bileşenlerinin süreç içi bildirim servislerine (`IJobProgressNotifier`, `INotificationNotifier`) abone olmasıyla yapılır. Ayrı bir SignalR hub'ı ve `@microsoft/signalr` JS istemcisi eklenmez. Oynatıcı ilerlemeyi HTTP POST ile bildirir.

## Sonuçlar
- Ek JS kütüphanesi ve ikinci bağlantı yok.
- Bildirim zili gibi her sayfada bulunan bileşenler bir interaktif adadır; her sekme bir circuit açar (hedef ölçekte kabul edilebilir).
