using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MediaManager.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261130192838_P6_4_Series : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "IX_MediaItem_ParentId",
            table: "MediaItem");

        migrationBuilder.AddColumn<int>(
            name: "IndexNumber",
            table: "MediaItem",
            type: "INTEGER",
            nullable: true);

        migrationBuilder.AddColumn<int>(
            name: "IndexNumberEnd",
            table: "MediaItem",
            type: "INTEGER",
            nullable: true);

        migrationBuilder.AddColumn<DateOnly>(
            name: "PremiereDate",
            table: "MediaItem",
            type: "TEXT",
            nullable: true);

        migrationBuilder.AddColumn<Guid>(
            name: "SeriesId",
            table: "MediaItem",
            type: "TEXT",
            nullable: true);

        migrationBuilder.CreateIndex(
            name: "IX_MediaItem_ParentId_IndexNumber",
            table: "MediaItem",
            columns: new[] { "ParentId", "IndexNumber" });

        migrationBuilder.CreateIndex(
            name: "IX_MediaItem_SeriesId",
            table: "MediaItem",
            column: "SeriesId");

        migrationBuilder.AddForeignKey(
            name: "FK_MediaItem_MediaItem_SeriesId",
            table: "MediaItem",
            column: "SeriesId",
            principalTable: "MediaItem",
            principalColumn: "Id");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "FK_MediaItem_MediaItem_SeriesId",
            table: "MediaItem");

        migrationBuilder.DropIndex(
            name: "IX_MediaItem_ParentId_IndexNumber",
            table: "MediaItem");

        migrationBuilder.DropIndex(
            name: "IX_MediaItem_SeriesId",
            table: "MediaItem");

        migrationBuilder.DropColumn(
            name: "IndexNumber",
            table: "MediaItem");

        migrationBuilder.DropColumn(
            name: "IndexNumberEnd",
            table: "MediaItem");

        migrationBuilder.DropColumn(
            name: "PremiereDate",
            table: "MediaItem");

        migrationBuilder.DropColumn(
            name: "SeriesId",
            table: "MediaItem");

        migrationBuilder.CreateIndex(
            name: "IX_MediaItem_ParentId",
            table: "MediaItem",
            column: "ParentId");
    }
}
