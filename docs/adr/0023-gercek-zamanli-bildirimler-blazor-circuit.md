# ADR-0023: Gerçek zamanlı bildirimler Blazor circuit'i üzerinden

- **Durum:** Kabul edildi · **Tarih:** 2026-11-29

## Bağlam
P0, tarama ve transcoding ilerlemesi ile bildirimler için SignalR istiyor. Blazor Interactive Server zaten SignalR bağlantısı üzerinde çalışır.

## Karar
Gerçek zamanlı güncellemeler, Interactive Server bileşenlerinin süreç içi bildirim servislerine (`IJobProgressNotifier`, `INotificationNotifier`) abone olmasıyla yapılır. Ayrı bir SignalR hub'ı ve `@microsoft/signalr` JS istemcisi eklenmez. Oynatıcı ilerlemeyi HTTP POST ile bildirir.

## Sonuçlar
- Ek JS kütüphanesi ve ikinci bağlantı yok.
- Bildirim zili gibi her sayfada bulunan bileşenler bir interaktif adadır; her sekme bir circuit açar (hedef ölçekte kabul edilebilir).

## Uygulama notu (İB 9.3, 2026-12-06)
- İlk interaktif ada bildirim zilidir (`NotificationBell`, `@rendermode InteractiveServer`). Bileşen `NotificationNotifier` sinyaline (tekil, süreç içi) abone olur. Sinyal yalnızca kullanıcı kimliğini taşır; içerik, bileşenin kendi kapsamında açtığı `NotificationService` ile okunur.
- Circuit içinde `HttpContext` yoktur. Bu yüzden kullanıcı kimliği `AddCascadingAuthenticationState` ile gelen kimlik durumundan alınır; `ICurrentUser` yalnızca HTTP isteklerinde geçerlidir.
- Çerçeve `/_blazor` ucunu anonim erişime açık eşler. `InteractiveCircuitAuthenticationMiddleware` oturumsuz bağlantıyı 401 ile reddeder.
- Bilinen sınır: Açık bir circuit, oturum iptal edildikten sonra bağlantı kopana kadar zil verisini okumayı sürdürebilir. Okunan veri yalnızca kullanıcının kendi bildirimleridir; sonraki her HTTP isteği iptali uygular.
