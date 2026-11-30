using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MediaManager.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261130175826_P6_3_Scanner : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<int>(
            name: "ExtraType",
            table: "MediaItem",
            type: "INTEGER",
            nullable: true);

        migrationBuilder.AddColumn<bool>(
            name: "IsUnmatched",
            table: "MediaItem",
            type: "INTEGER",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AddColumn<Guid>(
            name: "ParentId",
            table: "MediaItem",
            type: "TEXT",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "Fingerprint",
            table: "MediaFile",
            type: "TEXT",
            maxLength: 32,
            nullable: true);

        migrationBuilder.AddColumn<int>(
            name: "PartNumber",
            table: "MediaFile",
            type: "INTEGER",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "VersionLabel",
            table: "MediaFile",
            type: "TEXT",
            maxLength: 50,
            nullable: true);

        migrationBuilder.CreateTable(
            name: "ExternalSubtitle",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "TEXT", nullable: false),
                MediaFileId = table.Column<Guid>(type: "TEXT", nullable: false),
                RelativePath = table.Column<string>(type: "TEXT", maxLength: 1024, nullable: false, collation: "NOCASE"),
                Format = table.Column<string>(type: "TEXT", maxLength: 10, nullable: false),
                Language = table.Column<string>(type: "TEXT", maxLength: 3, nullable: true),
                IsForced = table.Column<bool>(type: "INTEGER", nullable: false),
                IsDefault = table.Column<bool>(type: "INTEGER", nullable: false),
                IsHearingImpaired = table.Column<bool>(type: "INTEGER", nullable: false),
                SizeBytes = table.Column<long>(type: "INTEGER", nullable: false),
                ModifiedAt = table.Column<DateTime>(type: "TEXT", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ExternalSubtitle", x => x.Id);
                table.ForeignKey(
                    name: "FK_ExternalSubtitle_MediaFile_MediaFileId",
                    column: x => x.MediaFileId,
                    principalTable: "MediaFile",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "ScanIssue",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "TEXT", nullable: false),
                JobId = table.Column<Guid>(type: "TEXT", nullable: true),
                LibraryFolderId = table.Column<Guid>(type: "TEXT", nullable: false),
                RelativePath = table.Column<string>(type: "TEXT", maxLength: 1024, nullable: true),
                Severity = table.Column<int>(type: "INTEGER", nullable: false),
                Code = table.Column<int>(type: "INTEGER", nullable: false),
                Detail = table.Column<string>(type: "TEXT", maxLength: 500, nullable: true),
                CreatedAt = table.Column<DateTime>(type: "TEXT", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ScanIssue", x => x.Id);
                table.ForeignKey(
                    name: "FK_ScanIssue_BackgroundJob_JobId",
                    column: x => x.JobId,
                    principalTable: "BackgroundJob",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_ScanIssue_LibraryFolder_LibraryFolderId",
                    column: x => x.LibraryFolderId,
                    principalTable: "LibraryFolder",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_MediaItem_ParentId",
            table: "MediaItem",
            column: "ParentId");

        migrationBuilder.CreateIndex(
            name: "IX_MediaFile_Fingerprint_Missing",
            table: "MediaFile",
            column: "Fingerprint",
            filter: "\"State\" = 2");

        migrationBuilder.CreateIndex(
            name: "IX_ExternalSubtitle_MediaFileId_RelativePath",
            table: "ExternalSubtitle",
            columns: new[] { "MediaFileId", "RelativePath" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_ScanIssue_JobId",
            table: "ScanIssue",
            column: "JobId");

        migrationBuilder.CreateIndex(
            name: "IX_ScanIssue_LibraryFolderId_CreatedAt",
            table: "ScanIssue",
            columns: new[] { "LibraryFolderId", "CreatedAt" });

        migrationBuilder.AddForeignKey(
            name: "FK_MediaItem_MediaItem_ParentId",
            table: "MediaItem",
            column: "ParentId",
            principalTable: "MediaItem",
            principalColumn: "Id",
            onDelete: ReferentialAction.Cascade);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "FK_MediaItem_MediaItem_ParentId",
            table: "MediaItem");

        migrationBuilder.DropTable(
            name: "ExternalSubtitle");

        migrationBuilder.DropTable(
            name: "ScanIssue");

        migrationBuilder.DropIndex(
            name: "IX_MediaItem_ParentId",
            table: "MediaItem");

        migrationBuilder.DropIndex(
            name: "IX_MediaFile_Fingerprint_Missing",
            table: "MediaFile");

        migrationBuilder.DropColumn(
            name: "ExtraType",
            table: "MediaItem");

        migrationBuilder.DropColumn(
            name: "IsUnmatched",
            table: "MediaItem");

        migrationBuilder.DropColumn(
            name: "ParentId",
            table: "MediaItem");

        migrationBuilder.DropColumn(
            name: "Fingerprint",
            table: "MediaFile");

        migrationBuilder.DropColumn(
            name: "PartNumber",
            table: "MediaFile");

        migrationBuilder.DropColumn(
            name: "VersionLabel",
            table: "MediaFile");
    }
}
