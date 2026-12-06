using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MediaManager.Infrastructure.Persistence.Migrations;

/// <summary>
/// FTS5 arama indeksi (ADR-0021, Database-Design §3). EF modelinde yoktur; satırları <c>SearchIndexInterceptor</c> yazar, mevcut veriler
/// için uygulama başlarken indeks boşsa kurulur.
/// </summary>
public partial class _20261206121901_P9_1_Search : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            CREATE VIRTUAL TABLE search_index USING fts5(
              item_id UNINDEXED, kind UNINDEXED, library_id UNINDEXED, text,
              tokenize = 'unicode61 remove_diacritics 2'
            );
            """);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("DROP TABLE search_index;");
    }
}
