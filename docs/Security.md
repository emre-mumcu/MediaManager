# Güvenlik Önlemleri

> Bu belge, uygulamadaki güvenlik önlemlerini ve her birinin nasıl doğrulandığını tek yerde toplar. Okuyucu projeye katkı
> veren geliştiricidir. Tehdit listesi ve risk değerlendirmesi [Risks.md](Risks.md)'dedir; kararlar ilgili ADR'lerdedir.
> Phase 5 (İB 5.8) itibarıyla günceldir.

## Ağ ve taşıma

| Önlem | Ayrıntı | Doğrulama |
|---|---|---|
| Yalnızca yerel ağ (S4) | `LocalNetworkOnlyMiddleware` loopback, özel IPv4 aralıkları, ULA/link-local ve sunucuyla aynı IPv6 önekindeki adresler dışındaki istekleri 403 ile reddeder. `X-Forwarded-For` dikkate alınmaz | `LocalNetworkOnlyMiddlewareTests` |
| Dinleme adresi | Üretimde bütün arayüzler, Development'ta yalnızca loopback (`MediaManager:Network:ListenOnLocalNetwork`) | `TcpPortProbeTests` |
| Yalnızca HTTPS | HTTP dinlenmez. Sertifika yerel kök CA ile imzalıdır, 800 gün geçerlidir, gerektiğinde açılışta yenilenir (ADR-0025 güncellemesi). PFX parolaları Data Protection ile şifrelidir | `CertificateTests`; gerçek çalıştırmada TLS 1.3 ve zincir doğrulaması |
| HSTS yok | Kök sertifikaya henüz güvenmemiş cihazlar uyarıyı geçemez hale gelirdi | `SecurityHeadersTests` |

## Tarayıcı tarafı

| Önlem | Ayrıntı | Doğrulama |
|---|---|---|
| CSP (S5, S9) | Yalnızca `self`. İstisnalar: Bootstrap'in CSS içindeki `data:` SVG simgeleri (`img-src`), video oynatıcının MSE için `blob:` adresleri (`media-src`, `worker-src`). `frame-ancestors 'none'`, `object-src 'none'` | `SecurityHeadersTests`; Edge'de CSP ihlali olmadan gezinme |
| Satır içi betik/stil yok | Sayfalarda `<script>` yalnızca `src` ile; `style` özniteliği ve `on*` olay öznitelikleri yok | `SecurityHeadersTests`, `FrontendRulesTests` |
| Diğer başlıklar | `X-Content-Type-Options: nosniff`, `X-Frame-Options: DENY`, `Referrer-Policy: no-referrer`, `Permissions-Policy`, `Cross-Origin-Opener/Resource-Policy: same-origin` | `SecurityHeadersTests` |
| Harici kaynak yok (S5) | İşaretleme ve stillerde `http(s)://` kaynak yok; bütün kaynaklar yerel; telemetri paketi yok | `FrontendRulesTests`, `OfflineDependencyTests` |

## Kimlik doğrulama ve oturum

| Önlem | Ayrıntı | Doğrulama |
|---|---|---|
| Çerezler | `__Host-mm` (kimlik), `__Host-mm.2fa`, `__Host-mm.trusted`: HttpOnly, Secure, SameSite=Strict | `AuthenticationTests`, `TwoFactorTests` |
| Sunucu tarafı oturumlar | Her istekte doğrulanır; iptal en geç 60 sn'de etkili (ADR-0014) | `SessionTests` |
| Kaba kuvvet (S6) | 5 hatalı deneme → 15 dk kilit (parola ve 2FA kodu); giriş, 2FA, yeniden doğrulama ve kayıt formları IP başına dakikada 10 | `AuthenticationTests`, `TwoFactorTests`, `InvitationTests` |
| 2FA sırları (S7) | Authenticator anahtarı şifreli, kurtarma kodları SHA-256 hash'li (ADR-0013) | `IdentityStoreTests`, `TwoFactorAccountsTests` |
| Yeniden kimlik doğrulama | Parola, 2FA ayarları ve kullanıcı silme için son 10 dk | `TwoFactorTests` |
| CSRF (S10) | Blazor formları antiforgery token; `/api` altındaki durum değiştiren uçlar `X-MM-Request: 1` başlığı ister | `SecurityHeadersTests` (uç taraması), `ProgressApiTests` |
| Davetler (S13) | Tek kullanımlık, 7 gün, SHA-256 özet | `InvitationTests` |
| `reset-admin` (S17) | Yalnızca yerel yönetici yetkisiyle, komut satırından | `AdminRecoveryCommandTests` |

## Yetkilendirme ve veri erişimi

| Önlem | Ayrıntı | Doğrulama |
|---|---|---|
| Merkezi erişim (S1, S2) | Bütün içerik sorguları `MediaAccess` üzerinden; erişilemeyen kaynak 404 (ADR-0015) | `AccessControlTests` (uç taraması), `MediaAccessTests` |
| Yetki tablosu | Kullanıcı yönetimi `UserManagementPolicy` (Architecture §5.5) | `UserManagementPolicyTests`, `UserManagementTests` |
| Dosya yolu (S3) | İstemci yol göndermez; çözülen yol kütüphane klasörünün içinde kalmalı, junction izlenmez | `ResolveFullPathTests`, `StreamableFilesTests` |
| Hassas veri loglanmaz (S14) | Parola, kod, anahtar ve geçici parola loglara ve denetim kayıtlarına yazılmaz | `SensitivePropertyMaskerTests`, `AdminRecoveryCommandTests` |

## Bilinen sınırlamalar

- Aynı TOTP kodu kendi 30 saniyelik penceresinde tekrar kullanılabilir (Identity varsayılanı). Kilitleme ve hız sınırı deneme saldırısını sınırlar.
- Kullanıcının kendi sertifikasını yüklemesi ve sertifikayı yeniden üretme düğmesi yönetim panelinde gelecek (Phase 10).
