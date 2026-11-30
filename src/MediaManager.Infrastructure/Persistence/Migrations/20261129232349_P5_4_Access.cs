using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace MediaManager.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261129232349_P5_4_Access : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<Guid>(
            name: "DefaultContentRatingId",
            table: "MediaLibrary",
            type: "TEXT",
            nullable: true);

        migrationBuilder.AddColumn<Guid>(
            name: "ContentRatingId",
            table: "MediaItem",
            type: "TEXT",
            nullable: true);

        migrationBuilder.CreateTable(
            name: "ContentRating",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "TEXT", nullable: false),
                Code = table.Column<string>(type: "TEXT", maxLength: 10, nullable: false),
                MinAge = table.Column<int>(type: "INTEGER", nullable: false),
                SortOrder = table.Column<int>(type: "INTEGER", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ContentRating", x => x.Id);
            });

        migrationBuilder.CreateTable(
            name: "UserLibraryAccess",
            columns: table => new
            {
                UserId = table.Column<Guid>(type: "TEXT", nullable: false),
                LibraryId = table.Column<Guid>(type: "TEXT", nullable: false),
                GrantedAt = table.Column<DateTime>(type: "TEXT", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_UserLibraryAccess", x => new { x.UserId, x.LibraryId });
                table.ForeignKey(
                    name: "FK_UserLibraryAccess_AspNetUsers_UserId",
                    column: x => x.UserId,
                    principalTable: "AspNetUsers",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_UserLibraryAccess_MediaLibrary_LibraryId",
                    column: x => x.LibraryId,
                    principalTable: "MediaLibrary",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.InsertData(
            table: "ContentRating",
            columns: new[] { "Id", "Code", "MinAge", "SortOrder" },
            values: new object[,]
            {
                { new Guid("019a0000-0000-7000-8000-0000000000b0"), "0+", 0, 0 },
                { new Guid("019a0000-0000-7000-8000-0000000000b7"), "7+", 7, 1 },
                { new Guid("019a0000-0000-7000-8000-0000000000bd"), "13+", 13, 2 },
                { new Guid("019a0000-0000-7000-8000-0000000000c0"), "16+", 16, 3 },
                { new Guid("019a0000-0000-7000-8000-0000000000c2"), "18+", 18, 4 }
            });

        migrationBuilder.CreateIndex(
            name: "IX_MediaLibrary_DefaultContentRatingId",
            table: "MediaLibrary",
            column: "DefaultContentRatingId");

        migrationBuilder.CreateIndex(
            name: "IX_MediaItem_ContentRatingId",
            table: "MediaItem",
            column: "ContentRatingId");

        migrationBuilder.CreateIndex(
            name: "IX_ContentRating_Code",
            table: "ContentRating",
            column: "Code",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_UserLibraryAccess_LibraryId",
            table: "UserLibraryAccess",
            column: "LibraryId");

        migrationBuilder.AddForeignKey(
            name: "FK_MediaItem_ContentRating_ContentRatingId",
            table: "MediaItem",
            column: "ContentRatingId",
            principalTable: "ContentRating",
            principalColumn: "Id",
            onDelete: ReferentialAction.SetNull);

        migrationBuilder.AddForeignKey(
            name: "FK_MediaLibrary_ContentRating_DefaultContentRatingId",
            table: "MediaLibrary",
            column: "DefaultContentRatingId",
            principalTable: "ContentRating",
            principalColumn: "Id",
            onDelete: ReferentialAction.SetNull);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "FK_MediaItem_ContentRating_ContentRatingId",
            table: "MediaItem");

        migrationBuilder.DropForeignKey(
            name: "FK_MediaLibrary_ContentRating_DefaultContentRatingId",
            table: "MediaLibrary");

        migrationBuilder.DropTable(
            name: "ContentRating");

        migrationBuilder.DropTable(
            name: "UserLibraryAccess");

        migrationBuilder.DropIndex(
            name: "IX_MediaLibrary_DefaultContentRatingId",
            table: "MediaLibrary");

        migrationBuilder.DropIndex(
            name: "IX_MediaItem_ContentRatingId",
            table: "MediaItem");

        migrationBuilder.DropColumn(
            name: "DefaultContentRatingId",
            table: "MediaLibrary");

        migrationBuilder.DropColumn(
            name: "ContentRatingId",
            table: "MediaItem");
    }
}
