using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MediaManager.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261201134343_P6_5_Metadata : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<int>(
            name: "LockedFields",
            table: "MediaItem",
            type: "INTEGER",
            nullable: false,
            defaultValue: 0);

        migrationBuilder.AddColumn<DateTime>(
            name: "MetadataRefreshedAt",
            table: "MediaItem",
            type: "TEXT",
            nullable: true);

        migrationBuilder.AddColumn<DateTime>(
            name: "NfoModifiedAt",
            table: "MediaItem",
            type: "TEXT",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "OriginalLanguage",
            table: "MediaItem",
            type: "TEXT",
            maxLength: 3,
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "OriginalTitle",
            table: "MediaItem",
            type: "TEXT",
            maxLength: 500,
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "Overview",
            table: "MediaItem",
            type: "TEXT",
            maxLength: 10000,
            nullable: true);

        migrationBuilder.AddColumn<int>(
            name: "PersonalRating",
            table: "MediaItem",
            type: "INTEGER",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "EmbeddedGenres",
            table: "MediaFile",
            type: "TEXT",
            maxLength: 500,
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "EmbeddedOverview",
            table: "MediaFile",
            type: "TEXT",
            maxLength: 10000,
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "EmbeddedTitle",
            table: "MediaFile",
            type: "TEXT",
            maxLength: 500,
            nullable: true);

        migrationBuilder.AddColumn<int>(
            name: "EmbeddedYear",
            table: "MediaFile",
            type: "INTEGER",
            nullable: true);

        migrationBuilder.CreateTable(
            name: "Collection",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "TEXT", nullable: false),
                CreatedAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                Name = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false, collation: "MM_TR"),
                NormalizedName = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Collection", x => x.Id);
            });

        migrationBuilder.CreateTable(
            name: "Genre",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "TEXT", nullable: false),
                Name = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false, collation: "MM_TR"),
                NormalizedName = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Genre", x => x.Id);
            });

        migrationBuilder.CreateTable(
            name: "MediaItemCountry",
            columns: table => new
            {
                Code = table.Column<string>(type: "TEXT", maxLength: 2, nullable: false),
                MediaItemId = table.Column<Guid>(type: "TEXT", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_MediaItemCountry", x => new { x.MediaItemId, x.Code });
                table.ForeignKey(
                    name: "FK_MediaItemCountry_MediaItem_MediaItemId",
                    column: x => x.MediaItemId,
                    principalTable: "MediaItem",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "Person",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "TEXT", nullable: false),
                Name = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false, collation: "MM_TR"),
                NormalizedName = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Person", x => x.Id);
            });

        migrationBuilder.CreateTable(
            name: "Tag",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "TEXT", nullable: false),
                Name = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false, collation: "MM_TR"),
                NormalizedName = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Tag", x => x.Id);
            });

        migrationBuilder.CreateTable(
            name: "CollectionItem",
            columns: table => new
            {
                CollectionId = table.Column<Guid>(type: "TEXT", nullable: false),
                MediaItemId = table.Column<Guid>(type: "TEXT", nullable: false),
                SortOrder = table.Column<int>(type: "INTEGER", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_CollectionItem", x => new { x.CollectionId, x.MediaItemId });
                table.ForeignKey(
                    name: "FK_CollectionItem_Collection_CollectionId",
                    column: x => x.CollectionId,
                    principalTable: "Collection",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_CollectionItem_MediaItem_MediaItemId",
                    column: x => x.MediaItemId,
                    principalTable: "MediaItem",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "MediaItemGenre",
            columns: table => new
            {
                GenreId = table.Column<Guid>(type: "TEXT", nullable: false),
                MediaItemId = table.Column<Guid>(type: "TEXT", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_MediaItemGenre", x => new { x.GenreId, x.MediaItemId });
                table.ForeignKey(
                    name: "FK_MediaItemGenre_Genre_GenreId",
                    column: x => x.GenreId,
                    principalTable: "Genre",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_MediaItemGenre_MediaItem_MediaItemId",
                    column: x => x.MediaItemId,
                    principalTable: "MediaItem",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "MediaPerson",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "TEXT", nullable: false),
                MediaItemId = table.Column<Guid>(type: "TEXT", nullable: false),
                PersonId = table.Column<Guid>(type: "TEXT", nullable: false),
                Role = table.Column<int>(type: "INTEGER", nullable: false),
                CharacterName = table.Column<string>(type: "TEXT", maxLength: 200, nullable: true),
                SortOrder = table.Column<int>(type: "INTEGER", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_MediaPerson", x => x.Id);
                table.ForeignKey(
                    name: "FK_MediaPerson_MediaItem_MediaItemId",
                    column: x => x.MediaItemId,
                    principalTable: "MediaItem",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_MediaPerson_Person_PersonId",
                    column: x => x.PersonId,
                    principalTable: "Person",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "MediaItemTag",
            columns: table => new
            {
                MediaItemId = table.Column<Guid>(type: "TEXT", nullable: false),
                TagId = table.Column<Guid>(type: "TEXT", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_MediaItemTag", x => new { x.MediaItemId, x.TagId });
                table.ForeignKey(
                    name: "FK_MediaItemTag_MediaItem_MediaItemId",
                    column: x => x.MediaItemId,
                    principalTable: "MediaItem",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_MediaItemTag_Tag_TagId",
                    column: x => x.TagId,
                    principalTable: "Tag",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_Collection_NormalizedName",
            table: "Collection",
            column: "NormalizedName",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_CollectionItem_MediaItemId",
            table: "CollectionItem",
            column: "MediaItemId");

        migrationBuilder.CreateIndex(
            name: "IX_Genre_NormalizedName",
            table: "Genre",
            column: "NormalizedName",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_MediaItemCountry_Code",
            table: "MediaItemCountry",
            column: "Code");

        migrationBuilder.CreateIndex(
            name: "IX_MediaItemGenre_GenreId",
            table: "MediaItemGenre",
            column: "GenreId");

        migrationBuilder.CreateIndex(
            name: "IX_MediaItemGenre_MediaItemId",
            table: "MediaItemGenre",
            column: "MediaItemId");

        migrationBuilder.CreateIndex(
            name: "IX_MediaItemTag_TagId",
            table: "MediaItemTag",
            column: "TagId");

        migrationBuilder.CreateIndex(
            name: "IX_MediaPerson_MediaItemId_SortOrder",
            table: "MediaPerson",
            columns: new[] { "MediaItemId", "SortOrder" });

        migrationBuilder.CreateIndex(
            name: "IX_MediaPerson_PersonId",
            table: "MediaPerson",
            column: "PersonId");

        migrationBuilder.CreateIndex(
            name: "IX_Person_NormalizedName",
            table: "Person",
            column: "NormalizedName");

        migrationBuilder.CreateIndex(
            name: "IX_Tag_NormalizedName",
            table: "Tag",
            column: "NormalizedName",
            unique: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "CollectionItem");

        migrationBuilder.DropTable(
            name: "MediaItemCountry");

        migrationBuilder.DropTable(
            name: "MediaItemGenre");

        migrationBuilder.DropTable(
            name: "MediaItemTag");

        migrationBuilder.DropTable(
            name: "MediaPerson");

        migrationBuilder.DropTable(
            name: "Collection");

        migrationBuilder.DropTable(
            name: "Genre");

        migrationBuilder.DropTable(
            name: "Tag");

        migrationBuilder.DropTable(
            name: "Person");

        migrationBuilder.DropColumn(
            name: "LockedFields",
            table: "MediaItem");

        migrationBuilder.DropColumn(
            name: "MetadataRefreshedAt",
            table: "MediaItem");

        migrationBuilder.DropColumn(
            name: "NfoModifiedAt",
            table: "MediaItem");

        migrationBuilder.DropColumn(
            name: "OriginalLanguage",
            table: "MediaItem");

        migrationBuilder.DropColumn(
            name: "OriginalTitle",
            table: "MediaItem");

        migrationBuilder.DropColumn(
            name: "Overview",
            table: "MediaItem");

        migrationBuilder.DropColumn(
            name: "PersonalRating",
            table: "MediaItem");

        migrationBuilder.DropColumn(
            name: "EmbeddedGenres",
            table: "MediaFile");

        migrationBuilder.DropColumn(
            name: "EmbeddedOverview",
            table: "MediaFile");

        migrationBuilder.DropColumn(
            name: "EmbeddedTitle",
            table: "MediaFile");

        migrationBuilder.DropColumn(
            name: "EmbeddedYear",
            table: "MediaFile");
    }
}
