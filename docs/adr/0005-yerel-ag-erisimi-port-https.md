# ADR-0005: Yalnızca yerel ağ erişimi, port seçimi ve HTTPS

- **Durum:** Kabul edildi
- **Tarih:** 2026-11-29

## Bağlam
Sunucu yalnızca kullanıcının bilgisayarından ve ev içi yerel ağdan kullanılacak; internetten erişim olmayacak. Cookie'lerin `Secure` bayrağı HTTPS gerektirir. Yaygın uygulamalarla çakışmayan sabit ve öngörülebilir bir port gerekiyor.

## Karar
**Ağ erişimi**
- Yalnızca localhost ve yerel ağ. Kaynak IP'si loopback veya özel ağ aralığında olmayan (IPv4: 10/8, 172.16/12, 192.168/16, 169.254/16; IPv6: ::1, fc00::/7, fe80::/10) istekler middleware tarafından reddedilir.
- **Ek (Tur 3, 2026-11-29):** Evdeki cihazlar sunucuya global IPv6 adresiyle de bağlanabilir. Bu nedenle sunucunun kendi ağ arayüzleriyle **aynı IPv6 önekinde** bulunan adresler de yerel kabul edilir (Risks.md S4).
- Windows Güvenlik Duvarı kuralı program bazlıdır (ADR-0024), yalnızca Private profilde ve **RemoteAddress = LocalSubnet** ile açılır.
- Phase 3'te (kimlik doğrulama öncesi) uygulama yalnızca localhost'u dinler.

**Port**
- Varsayılan 11977. Doluysa 12977, 13977, … 19977 sırasıyla denenir; hiçbiri boş değilse açık bir hatayla durulur.
- Seçilen port log, konsol ve Server Information sayfasında gösterilir.
- Port yapılandırmada sabitlenebilir; sabit port doluysa otomatik geçiş yapılmaz.

**HTTPS**
- İlk kurulumda self-signed sertifika üretilir; kullanıcı kendi sertifikasını yükleyebilir. Sertifikanın cihazlara güvenilir olarak eklenmesi belgelenir.

## Alternatifler
- **Yerel ağda HTTP:** `Secure` cookie ve bazı tarayıcı API'leri çalışmaz; reddedildi.
- **Reverse proxy:** Ek bir harici uygulama kurulumu gerektirir; reddedildi.

## Sonuçlar
- Modemde yanlışlıkla port yönlendirmesi açılsa bile istekler reddedilir.
- Otomatik port geçişi yer imlerini bozabilir; bu yüzden port sabitleme seçeneği vardır.
