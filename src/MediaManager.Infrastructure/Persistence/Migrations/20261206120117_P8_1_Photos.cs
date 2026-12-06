using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MediaManager.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261206120117_P8_1_Photos : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<DateTime>(
            name: "DateTaken",
            table: "MediaItem",
            type: "TEXT",
            nullable: true);

        migrationBuilder.CreateTable(
            name: "PhotoMetadata",
            columns: table => new
            {
                MediaItemId = table.Column<Guid>(type: "TEXT", nullable: false),
                Width = table.Column<int>(type: "INTEGER", nullable: false),
                Height = table.Column<int>(type: "INTEGER", nullable: false),
                Orientation = table.Column<int>(type: "INTEGER", nullable: false),
                TakenAtLocal = table.Column<DateTime>(type: "TEXT", nullable: true),
                TakenAtSource = table.Column<int>(type: "INTEGER", nullable: false),
                CameraMake = table.Column<string>(type: "TEXT", maxLength: 100, nullable: true),
                CameraModel = table.Column<string>(type: "TEXT", maxLength: 100, nullable: true),
                LensModel = table.Column<string>(type: "TEXT", maxLength: 100, nullable: true),
                FocalLengthMm = table.Column<double>(type: "REAL", nullable: true),
                Aperture = table.Column<double>(type: "REAL", nullable: true),
                ExposureTime = table.Column<string>(type: "TEXT", maxLength: 100, nullable: true),
                Iso = table.Column<int>(type: "INTEGER", nullable: true),
                Latitude = table.Column<double>(type: "REAL", nullable: true),
                Longitude = table.Column<double>(type: "REAL", nullable: true),
                Format = table.Column<string>(type: "TEXT", maxLength: 10, nullable: false),
                IsSupported = table.Column<bool>(type: "INTEGER", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_PhotoMetadata", x => x.MediaItemId);
                table.ForeignKey(
                    name: "FK_PhotoMetadata_MediaItem_MediaItemId",
                    column: x => x.MediaItemId,
                    principalTable: "MediaItem",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_MediaItem_LibraryId_DateTaken",
            table: "MediaItem",
            columns: new[] { "LibraryId", "DateTaken" });

        migrationBuilder.CreateIndex(
            name: "IX_PhotoMetadata_CameraModel",
            table: "PhotoMetadata",
            column: "CameraModel");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "PhotoMetadata");

        migrationBuilder.DropIndex(
            name: "IX_MediaItem_LibraryId_DateTaken",
            table: "MediaItem");

        migrationBuilder.DropColumn(
            name: "DateTaken",
            table: "MediaItem");
    }
}
