# ADR-0007: Application katmanında EF Core soyutlamaları

- **Durum:** Kabul edildi · **Tarih:** 2026-11-29

## Bağlam
CLAUDE.md generic repository ve kendi Unit of Work katmanını yasaklıyor. Application'ın veriyi sorgulayabilmesi için ya repository katmanı ya da EF Core'a doğrudan erişim gerekiyor.

## Karar
Application, `Microsoft.EntityFrameworkCore` paketine (yalnızca soyutlamalar; provider değil) referans verir ve `IMediaDbContext` arayüzünü (`DbSet<T>` özellikleri ve `SaveChangesAsync`) tanımlar. `MediaDbContext` Infrastructure'da bu arayüzü uygular. SQLite provider, ham SQL ve PRAGMA kullanımı yalnızca Infrastructure'dadır. Domain hiçbir pakete bağımlı değildir.

## Alternatifler
- **Her aggregate için repository:** Gereksiz soyutlama; reddedildi.
- **Application'ın Infrastructure'a referans vermesi:** Bağımlılık yönünü bozar; reddedildi.

## Sonuçlar
- LINQ sorguları Application servislerinde yazılır ve test edilir (gerçek SQLite ile).
- FTS5 araması gibi provider'a özgü işlemler, Application'da tanımlanan ayrı sözleşmelerle (`ISearchIndex`) yapılır.
