# Proje Durumu

> Bu dosya projenin kalıcı hafızasıdır. Oturum kaybolursa çalışma buradan devam eder.
> Her iş biriminin, turun ve fazın sonunda güncellenir (bkz. CLAUDE.md §0).

**Son güncelleme:** 2026-11-29
**Güncel faz:** Phase 1 — Analysis & Architecture
**Güncel adım:** Tur 2 (Mimari) onaylandı ve commit'lendi → **Tur 3 (Plan)**

---

## Faz ilerlemesi

| Faz | Durum |
|---|---|
| Phase 1 — Analysis & Architecture | Devam ediyor (Tur 1 ✔, Tur 2 ✔, Tur 3 ☐) |
| Phase 2 — Foundation | Başlamadı |
| Phase 3 — Walking Skeleton | Başlamadı |
| Phase 4 — UI Foundation | Başlamadı |
| Phase 5 — Identity & Security | Başlamadı |
| Phase 6 — Media Management | Başlamadı |
| Phase 7 — Playback | Başlamadı |
| Phase 8 — Photo Gallery | Başlamadı |
| Phase 9 — Advanced Features | Başlamadı |
| Phase 10 — Administration | Başlamadı |
| Phase 11 — Quality & Release | Başlamadı |

---

## Geliştirme ortamı (2026-11-29 itibarıyla doğrulandı)

| Bileşen | Durum |
|---|---|
| .NET SDK | 11.0.100 (ASP.NET Core runtime 11.0.0) |
| Git | 2.56.1; yerel depo, `main` dalı, uzak depo yok |
| FFmpeg / FFprobe | 9.0.2 (gyan.dev full build), `C:\FFmpeg\bin`, PATH'te |
| NVENC | `h264_nvenc`, `hevc_nvenc`, `av1_nvenc` FFmpeg'de mevcut |
| Donanım | AMD Ryzen 9 8940HX, NVIDIA RTX 5070 Laptop GPU |
| Node.js | Yok (gerekmiyor) |
| IDE | Visual Studio yok; `dotnet` CLI ile geliştirme |
| Disk | Depo A: (≈45 GB boş). Geliştirme verisi `C:\ProgramData\MediaManager-Dev\` |
| Test medyası | `TestVideo/` (depo kökü, `.gitignore`'da; kullanıcı dolduracak) |

---

## Alınan kararlar (Tur 1)

Ayrıntılar P0.md ve CLAUDE.md'ye işlendi.

| # | Karar | Kayıt |
|---|---|---|
| 1 | UI modeli yalnızca Blazor Web App (Static SSR + Interactive Server) | ADR-0001 |
| 2 | **Bootstrap 5** (5.3.x) kullanılır; Bootstrap 6 alpha olduğu için kullanılmaz | ADR-0002 |
| 3 | **Tamamen çevrimdışı / izole sistem.** Hiçbir harici metadata servisi (TMDB vb.), CDN, telemetri, e-posta yok | ADR-0003 |
| 4 | Kapak/backdrop görselleri videodan alınan kareden üretilir (varsayılan 1. dakika, siyah kare atlanır); kullanıcı başka kare seçebilir veya görsel yükleyebilir | ADR-0003, P0 §6 |
| 5 | hls.js istisnası (yerel dosya) | ADR-0004 |
| 6 | Yalnızca localhost + yerel ağ; internet erişimi yok; özel ağ dışı IP'ler reddedilir; self-signed HTTPS | ADR-0005 |
| 7 | Port 11977; doluysa 12977, 13977, … 19977 | ADR-0005 |
| 8 | NVENC (h264_nvenc) v1'de libx264'ün yanında ikinci encoder | ADR-0006 |
| 9 | **Fotoğraf galerisi** v1 kapsamına alındı (Phase 8). Müzik v1 dışında | P0 §6A |
| 10 | `MediaManager.exe reset-admin` ile yerel yönetici kurtarma | P0 §5 |
| 11 | İzleme eşikleri: <%5 "Devam Et"e eklenmez, ≥%90 izlendi | P0 §7 |
| 12 | Birden fazla disk/klasör medya kaynağı; bağlı olmayan kaynak "Çevrimdışı" gösterilir, içerik silinmez | P0 §6 |
| 13 | Proje kapalı/kişisel; dağıtılmayacak | P0 §1 |
| 14 | Hedef ölçek: 10.000 film, 50.000 bölüm, 100.000 fotoğraf, 10 kullanıcı, 2 eşzamanlı transcoding | P0 §15 |
| 15 | Varsayılan arayüz dili Türkçe | P0 §8 |
| 16 | Geliştirme verisi `C:\ProgramData\MediaManager-Dev\` | P0 §16 |
| 17 | Git: yerel `main`; her iş birimi kullanıcı onayıyla commit | CLAUDE.md §1 |
| 18 | Phase 3'te kimlik doğrulama yok → uygulama yalnızca localhost dinler | P0 §19 |
| 19 | Bootstrap Sass kaynakları depoya kopyalanır (Node yok); tema derlemesindeki Sass deprecation uyarıları kapsam dışı | P0 §2 |
| 20 | Otomatik test medyası FFmpeg ile sentetik üretilir | P0 §17 |
| 21 | E-posta/SMTP özellikleri yok; parola sıfırlama admin veya `reset-admin` ile | P0 §5 |

---

## Alınan kararlar (Tur 2, onaylandı)

Kaynaklar: [Architecture.md](Architecture.md), [Database-Design.md](Database-Design.md), ADR-0007 … ADR-0026.

| # | Karar | Kayıt |
|---|---|---|
| K1 | `tests/MediaManager.Testing` test yardımcı projesi (yalnızca testler referans verir) | Architecture §4, CLAUDE.md §3 |
| K2 | FamilyAdmin yetki tablosu | Architecture §5.5 |
| K3 | Gerçek zamanlı bildirimler Blazor circuit'i üzerinden, ayrı SignalR hub'ı yok | ADR-0023 |
| K4 | Görsel kimlik "Gece Seansı": lacivert-siyah, kehribar `#F2B544`, Inter. Phase 4'te maket | Architecture §8 |
| K5 | Phase 2–4 localhost'ta HTTP, Phase 5'ten itibaren HTTPS | ADR-0025 |
| K6 | NAS yok: servis sanal hesapla çalışır; UNC desteği kodda kalır ama test edilmez | Architecture §9, §11 |
| — | Diğer bütün Tur 2 kararları: TPH, GUID v7, UTC tarihler, UserItemData, şifreli 2FA, sunucu tarafı oturumlar, merkezi erişim kontrolü, Channels iş kuyruğu, SQLite yazma kapısı, parmak izi, HLS + Job Object, SkiaSharp + MetadataExtractor, Türkçe arama, Bootstrap/Blazor kuralları, self-contained servis, paketler | ADR-0007 … ADR-0026 |

## Açık sorular

Yok.

---

## Sıradaki adım

**Tur 3 — Plan** (P0 §21, madde 13–16): güvenlik riskleri, performans riskleri, aşamalı yol haritası, faz kabul kriterleri. Çıktı: `docs/Roadmap.md`, `docs/Risks.md`. Kod yazılmaz. Tur 3 onaylanınca Phase 1 kapanır, Phase 2 (Foundation) başlar.
