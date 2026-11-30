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

## Güncelleme (2026-11-30, kullanıcı kararı; İB 5.8)
Tek self-signed sunucu sertifikası yerine **yerel kök CA + sunucu sertifikası**:
- **Kök sertifika (CA):** İlk açılışta bir kez üretilir (RSA 3072, 10 yıl, yalnızca sertifika imzalama). Cihazlara yalnızca bu bir kez güvenilir olarak eklenir. Açık anahtarı `/certificate` adresinden indirilir.
- **Sunucu sertifikası:** CA ile imzalanır (RSA 3072, 800 gün, `serverAuth`, SAN: `localhost`, makine adı, `makine.local`, 127.0.0.1, ::1 ve yerel IP'ler).
- **Otomatik yenileme:** Açılışta süresi 30 günden az kaldıysa veya makine adı ya da yerel IP'ler SAN'da yoksa yenilenir. Cihazlarda yeniden işlem gerekmez.
- **Gerekçe:** iOS, 825 günden uzun geçerli TLS sunucu sertifikalarına güvenmez. Tek sertifika IP değişince yenilendiğinde her cihazda güven adımının tekrarlanması gerekirdi.
- **Saklama:** `Data\cert\` altında PFX dosyaları. Parolaları rastgele üretilir ve Data Protection ile (anahtar halkası DPAPI ile korunur) şifreli saklanır.
- **Sınırlama:** Kullanıcının kendi sertifikasını yüklemesi yönetim panelinde gelecek (Phase 10).
