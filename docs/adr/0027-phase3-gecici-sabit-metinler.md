# ADR-0027: Phase 3 geçici arayüzünde sabit Türkçe metinler (geçici istisna)

- **Durum:** Kapatıldı (İB 4.6, 2026-11-29) · **Tarih:** 2026-11-29

## Bağlam
CLAUDE.md §4, kullanıcıya görünen metinlerin kaynak dosyalarından (resx: TR/EN/DE) gelmesini ister. Çoklu dil altyapısı İB 4.4'te kurulur. Phase 3 arayüzü kasıtlı olarak minimal bir iskelettir ve İB 4.6'da tasarım sistemiyle baştan yazılacaktır (Roadmap Phase 3).

## Karar
Yalnızca Phase 3'te eklenen geçici sayfalarda (`Components/Pages/Skeleton/`) Türkçe metinler koda yazılabilir. Bu istisna:
- başka hiçbir dosyaya uygulanmaz,
- İB 4.6'da sayfalar yeniden yazılırken tamamen kaldırılır,
- `docs/Status.md`'de açık iş olarak izlenir.

Onaylayan: kullanıcı (2026-11-29).

## Kapanış (İB 4.6)
`Components/Pages/Skeleton/` klasörü ve `SkeletonFormat` silindi. Sayfalar `Pages/Home`, `Pages/Libraries` ve `Pages/Items` altında yeniden yazıldı; bütün metinler `MediaText`, `EnumText` ve `UiText` kaynaklarından gelir (ADR-0031). `ResourceFilesTests.Razor_markup_has_no_hardcoded_turkish_text` istisnanın geri gelmesini engeller.

## Sonuçlar
Phase 3 arayüzü yalnızca Türkçedir. İB 4.6'nın kabul kriteri ("koda gömülü kullanıcı metni yoktur") bu klasörün silinmesini veya yeniden yazılmasını gerektirir.
