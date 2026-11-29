# ADR-0025: HTTPS sertifikası ve fazlara göre geçiş

- **Durum:** Kabul edildi · **Tarih:** 2026-11-29

## Karar
- Phase 2–4 (kimlik doğrulama yok): uygulama yalnızca `127.0.0.1` ve `::1` üzerinde HTTP dinler.
- Phase 5'ten itibaren: HTTPS. Sertifika ilk kurulumda .NET `CertificateRequest` API'siyle üretilir (RSA 3072, 5 yıl, SAN: makine adı, `localhost`, yerel IP'ler). PFX parolası DPAPI ile korunur. Kullanıcı kendi sertifikasını yükleyebilir; açık anahtar `.cer` olarak indirilebilir.

## Alternatifler
- **`dotnet dev-certs`:** Yalnızca geliştirme amaçlı ve localhost için; reddedildi.
- **Harici araç (mkcert vb.):** Harici uygulama kurulumu gerektirir; reddedildi.

## Sonuçlar
Yerel ağdaki cihazlar ilk bağlantıda sertifika uyarısı görür; sertifikanın güvenilir olarak eklenmesi Installation.md'de anlatılır.
