using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MediaManager.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261201192315_P6_9_FileItemStateIndex : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "IX_MediaFile_MediaItemId",
            table: "MediaFile");

        migrationBuilder.CreateIndex(
            name: "IX_MediaFile_MediaItemId_State",
            table: "MediaFile",
            columns: new[] { "MediaItemId", "State" });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "IX_MediaFile_MediaItemId_State",
            table: "MediaFile");

        migrationBuilder.CreateIndex(
            name: "IX_MediaFile_MediaItemId",
            table: "MediaFile",
            column: "MediaItemId");
    }
}
