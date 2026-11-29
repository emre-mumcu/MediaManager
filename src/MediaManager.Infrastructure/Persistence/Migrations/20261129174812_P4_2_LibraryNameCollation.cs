using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MediaManager.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261129174812_P4_2_LibraryNameCollation : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AlterColumn<string>(
            name: "Name",
            table: "MediaLibrary",
            type: "TEXT",
            maxLength: 100,
            nullable: false,
            collation: "MM_TR",
            oldClrType: typeof(string),
            oldType: "TEXT",
            oldMaxLength: 100);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AlterColumn<string>(
            name: "Name",
            table: "MediaLibrary",
            type: "TEXT",
            maxLength: 100,
            nullable: false,
            oldClrType: typeof(string),
            oldType: "TEXT",
            oldMaxLength: 100,
            oldCollation: "MM_TR");
    }
}
