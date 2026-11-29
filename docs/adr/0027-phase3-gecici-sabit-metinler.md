# ADR-0027: Phase 3 geçici arayüzünde sabit Türkçe metinler (geçici istisna)

- **Durum:** Kabul edildi (geçici) · **Tarih:** 2026-11-29 · **Bitiş:** İB 4.6

## Bağlam
CLAUDE.md §4, kullanıcıya görünen metinlerin kaynak dosyalarından (resx: TR/EN/DE) gelmesini ister. Çoklu dil altyapısı İB 4.4'te kurulur. Phase 3 arayüzü kasıtlı olarak minimal bir iskelettir ve İB 4.6'da tasarım sistemiyle baştan yazılacaktır (Roadmap Phase 3).

## Karar
Yalnızca Phase 3'te eklenen geçici sayfalarda (`Components/Pages/Skeleton/`) Türkçe metinler koda yazılabilir. Bu istisna:
- başka hiçbir dosyaya uygulanmaz,
- İB 4.6'da sayfalar yeniden yazılırken tamamen kaldırılır,
- `docs/Status.md`'de açık iş olarak izlenir.

Onaylayan: kullanıcı (2026-11-29).

## Sonuçlar
Phase 3 arayüzü yalnızca Türkçedir. İB 4.6'nın kabul kriteri ("koda gömülü kullanıcı metni yoktur") bu klasörün silinmesini veya yeniden yazılmasını gerektirir.
