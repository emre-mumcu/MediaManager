# ADR-0013: 2FA verilerinin şifreli saklanması

- **Durum:** Kabul edildi · **Tarih:** 2026-11-29

## Bağlam
ASP.NET Core Identity, authenticator key'i ve recovery code'ları `AspNetUserTokens` tablosunda düz metin saklar (CLAUDE.md §5 bunu yasaklar).

## Karar
`UserStore`'dan türeyen `ProtectedUserStore`:
- Authenticator key'i `IDataProtector("MediaManager.Identity.AuthenticatorKey.v1")` ile şifreleyerek yazar, okurken çözer.
- Recovery code'ları SHA-256 hash olarak saklar (`ReplaceCodesAsync`, `RedeemCodeAsync`, `CountCodesAsync` ezilir). Kodlar yalnızca üretildiği anda bir kez gösterilir.

Data Protection anahtarları `Data\keys\` dizininde, makine kapsamlı DPAPI ile ve kısıtlı ACL ile korunur.

## Sonuçlar
- Veritabanı dosyası tek başına ele geçirilse bile TOTP anahtarları okunamaz.
- Backup, Data Protection anahtarlarını içermek zorundadır (P0 §14).
