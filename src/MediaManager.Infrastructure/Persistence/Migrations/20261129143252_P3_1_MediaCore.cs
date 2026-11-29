using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MediaManager.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261129143252_P3_1_MediaCore : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "MediaLibrary",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "TEXT", nullable: false),
                Name = table.Column<string>(type: "TEXT", maxLength: 100, nullable: false),
                NormalizedName = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false),
                Kind = table.Column<int>(type: "INTEGER", nullable: false),
                ScanIntervalMinutes = table.Column<int>(type: "INTEGER", nullable: false),
                WatchForChanges = table.Column<bool>(type: "INTEGER", nullable: false),
                SortOrder = table.Column<int>(type: "INTEGER", nullable: false),
                IsEnabled = table.Column<bool>(type: "INTEGER", nullable: false),
                CreatedAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                UpdatedAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                LastScanAt = table.Column<DateTime>(type: "TEXT", nullable: true),
                Version = table.Column<int>(type: "INTEGER", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_MediaLibrary", x => x.Id);
            });

        migrationBuilder.CreateTable(
            name: "LibraryFolder",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "TEXT", nullable: false),
                LibraryId = table.Column<Guid>(type: "TEXT", nullable: false),
                Path = table.Column<string>(type: "TEXT", maxLength: 1024, nullable: false, collation: "NOCASE"),
                IsNetworkPath = table.Column<bool>(type: "INTEGER", nullable: false),
                Status = table.Column<int>(type: "INTEGER", nullable: false),
                StatusMessage = table.Column<string>(type: "TEXT", maxLength: 500, nullable: true),
                LastCheckedAt = table.Column<DateTime>(type: "TEXT", nullable: true),
                LastOnlineAt = table.Column<DateTime>(type: "TEXT", nullable: true),
                LastScanAt = table.Column<DateTime>(type: "TEXT", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_LibraryFolder", x => x.Id);
                table.ForeignKey(
                    name: "FK_LibraryFolder_MediaLibrary_LibraryId",
                    column: x => x.LibraryId,
                    principalTable: "MediaLibrary",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "MediaItem",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "TEXT", nullable: false),
                Kind = table.Column<int>(type: "INTEGER", nullable: false),
                LibraryId = table.Column<Guid>(type: "TEXT", nullable: false),
                Title = table.Column<string>(type: "TEXT", maxLength: 500, nullable: false),
                SortTitle = table.Column<string>(type: "TEXT", maxLength: 500, nullable: false, collation: "MM_TR"),
                Year = table.Column<int>(type: "INTEGER", nullable: true),
                DateAdded = table.Column<DateTime>(type: "TEXT", nullable: false),
                DateModified = table.Column<DateTime>(type: "TEXT", nullable: false),
                Version = table.Column<int>(type: "INTEGER", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_MediaItem", x => x.Id);
                table.ForeignKey(
                    name: "FK_MediaItem_MediaLibrary_LibraryId",
                    column: x => x.LibraryId,
                    principalTable: "MediaLibrary",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "Artwork",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "TEXT", nullable: false),
                MediaItemId = table.Column<Guid>(type: "TEXT", nullable: false),
                Type = table.Column<int>(type: "INTEGER", nullable: false),
                Source = table.Column<int>(type: "INTEGER", nullable: false),
                FrameTimeTicks = table.Column<long>(type: "INTEGER", nullable: true),
                CachePath = table.Column<string>(type: "TEXT", maxLength: 300, nullable: false),
                Width = table.Column<int>(type: "INTEGER", nullable: false),
                Height = table.Column<int>(type: "INTEGER", nullable: false),
                Version = table.Column<int>(type: "INTEGER", nullable: false),
                CreatedAt = table.Column<DateTime>(type: "TEXT", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Artwork", x => x.Id);
                table.ForeignKey(
                    name: "FK_Artwork_MediaItem_MediaItemId",
                    column: x => x.MediaItemId,
                    principalTable: "MediaItem",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "MediaFile",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "TEXT", nullable: false),
                MediaItemId = table.Column<Guid>(type: "TEXT", nullable: false),
                LibraryFolderId = table.Column<Guid>(type: "TEXT", nullable: false),
                RelativePath = table.Column<string>(type: "TEXT", maxLength: 1024, nullable: false, collation: "NOCASE"),
                SizeBytes = table.Column<long>(type: "INTEGER", nullable: false),
                ModifiedAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                State = table.Column<int>(type: "INTEGER", nullable: false),
                MissingSince = table.Column<DateTime>(type: "TEXT", nullable: true),
                Container = table.Column<string>(type: "TEXT", maxLength: 100, nullable: true),
                DurationTicks = table.Column<long>(type: "INTEGER", nullable: true),
                Bitrate = table.Column<long>(type: "INTEGER", nullable: true),
                ProbedAt = table.Column<DateTime>(type: "TEXT", nullable: true),
                ProbeError = table.Column<string>(type: "TEXT", maxLength: 1000, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_MediaFile", x => x.Id);
                table.ForeignKey(
                    name: "FK_MediaFile_LibraryFolder_LibraryFolderId",
                    column: x => x.LibraryFolderId,
                    principalTable: "LibraryFolder",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_MediaFile_MediaItem_MediaItemId",
                    column: x => x.MediaItemId,
                    principalTable: "MediaItem",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "UserItemData",
            columns: table => new
            {
                UserId = table.Column<Guid>(type: "TEXT", nullable: false),
                MediaItemId = table.Column<Guid>(type: "TEXT", nullable: false),
                PositionTicks = table.Column<long>(type: "INTEGER", nullable: false),
                IsPlayed = table.Column<bool>(type: "INTEGER", nullable: false),
                PlayCount = table.Column<int>(type: "INTEGER", nullable: false),
                LastPlayedAt = table.Column<DateTime>(type: "TEXT", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_UserItemData", x => new { x.UserId, x.MediaItemId });
                table.ForeignKey(
                    name: "FK_UserItemData_MediaItem_MediaItemId",
                    column: x => x.MediaItemId,
                    principalTable: "MediaItem",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "MediaStream",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "TEXT", nullable: false),
                MediaFileId = table.Column<Guid>(type: "TEXT", nullable: false),
                StreamIndex = table.Column<int>(type: "INTEGER", nullable: false),
                Type = table.Column<int>(type: "INTEGER", nullable: false),
                Codec = table.Column<string>(type: "TEXT", maxLength: 50, nullable: false),
                Profile = table.Column<string>(type: "TEXT", maxLength: 100, nullable: true),
                Language = table.Column<string>(type: "TEXT", maxLength: 10, nullable: true),
                Title = table.Column<string>(type: "TEXT", maxLength: 200, nullable: true),
                IsDefault = table.Column<bool>(type: "INTEGER", nullable: false),
                IsForced = table.Column<bool>(type: "INTEGER", nullable: false),
                Width = table.Column<int>(type: "INTEGER", nullable: true),
                Height = table.Column<int>(type: "INTEGER", nullable: true),
                FrameRate = table.Column<double>(type: "REAL", nullable: true),
                BitDepth = table.Column<int>(type: "INTEGER", nullable: true),
                HdrFormat = table.Column<int>(type: "INTEGER", nullable: false),
                Channels = table.Column<int>(type: "INTEGER", nullable: true),
                ChannelLayout = table.Column<string>(type: "TEXT", maxLength: 50, nullable: true),
                Bitrate = table.Column<long>(type: "INTEGER", nullable: true),
                IsImageSubtitle = table.Column<bool>(type: "INTEGER", nullable: false),
                IsAttachedPicture = table.Column<bool>(type: "INTEGER", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_MediaStream", x => x.Id);
                table.ForeignKey(
                    name: "FK_MediaStream_MediaFile_MediaFileId",
                    column: x => x.MediaFileId,
                    principalTable: "MediaFile",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_Artwork_MediaItemId_Type",
            table: "Artwork",
            columns: new[] { "MediaItemId", "Type" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_LibraryFolder_LibraryId_Path",
            table: "LibraryFolder",
            columns: new[] { "LibraryId", "Path" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_LibraryFolder_Status",
            table: "LibraryFolder",
            column: "Status");

        migrationBuilder.CreateIndex(
            name: "IX_MediaFile_LibraryFolderId_RelativePath",
            table: "MediaFile",
            columns: new[] { "LibraryFolderId", "RelativePath" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_MediaFile_MediaItemId",
            table: "MediaFile",
            column: "MediaItemId");

        migrationBuilder.CreateIndex(
            name: "IX_MediaFile_State",
            table: "MediaFile",
            column: "State");

        migrationBuilder.CreateIndex(
            name: "IX_MediaItem_LibraryId_Kind_DateAdded",
            table: "MediaItem",
            columns: new[] { "LibraryId", "Kind", "DateAdded" },
            descending: new[] { false, false, true });

        migrationBuilder.CreateIndex(
            name: "IX_MediaItem_LibraryId_Kind_SortTitle",
            table: "MediaItem",
            columns: new[] { "LibraryId", "Kind", "SortTitle" });

        migrationBuilder.CreateIndex(
            name: "IX_MediaLibrary_NormalizedName",
            table: "MediaLibrary",
            column: "NormalizedName",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_MediaStream_MediaFileId_StreamIndex",
            table: "MediaStream",
            columns: new[] { "MediaFileId", "StreamIndex" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_UserItemData_ContinueWatching",
            table: "UserItemData",
            columns: new[] { "UserId", "LastPlayedAt" },
            descending: new[] { false, true },
            filter: "\"PositionTicks\" > 0 AND \"IsPlayed\" = 0");

        migrationBuilder.CreateIndex(
            name: "IX_UserItemData_MediaItemId",
            table: "UserItemData",
            column: "MediaItemId");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "Artwork");

        migrationBuilder.DropTable(
            name: "MediaStream");

        migrationBuilder.DropTable(
            name: "UserItemData");

        migrationBuilder.DropTable(
            name: "MediaFile");

        migrationBuilder.DropTable(
            name: "LibraryFolder");

        migrationBuilder.DropTable(
            name: "MediaItem");

        migrationBuilder.DropTable(
            name: "MediaLibrary");
    }
}
