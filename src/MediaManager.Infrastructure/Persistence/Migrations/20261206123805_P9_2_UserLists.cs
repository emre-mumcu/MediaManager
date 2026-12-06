using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MediaManager.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261206123805_P9_2_UserLists : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<DateTime>(
            name: "FavoriteAddedAt",
            table: "UserItemData",
            type: "TEXT",
            nullable: true);

        migrationBuilder.AddColumn<bool>(
            name: "InWatchlist",
            table: "UserItemData",
            type: "INTEGER",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AddColumn<bool>(
            name: "IsFavorite",
            table: "UserItemData",
            type: "INTEGER",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AddColumn<DateTime>(
            name: "WatchlistAddedAt",
            table: "UserItemData",
            type: "TEXT",
            nullable: true);

        migrationBuilder.CreateIndex(
            name: "IX_UserItemData_Favorites",
            table: "UserItemData",
            columns: new[] { "UserId", "FavoriteAddedAt" },
            filter: "\"IsFavorite\" = 1");

        migrationBuilder.CreateIndex(
            name: "IX_UserItemData_History",
            table: "UserItemData",
            columns: new[] { "UserId", "LastPlayedAt" },
            descending: new[] { false, true },
            filter: "\"LastPlayedAt\" IS NOT NULL");

        migrationBuilder.CreateIndex(
            name: "IX_UserItemData_Watchlist",
            table: "UserItemData",
            columns: new[] { "UserId", "WatchlistAddedAt" },
            filter: "\"InWatchlist\" = 1");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "IX_UserItemData_Favorites",
            table: "UserItemData");

        migrationBuilder.DropIndex(
            name: "IX_UserItemData_History",
            table: "UserItemData");

        migrationBuilder.DropIndex(
            name: "IX_UserItemData_Watchlist",
            table: "UserItemData");

        migrationBuilder.DropColumn(
            name: "FavoriteAddedAt",
            table: "UserItemData");

        migrationBuilder.DropColumn(
            name: "InWatchlist",
            table: "UserItemData");

        migrationBuilder.DropColumn(
            name: "IsFavorite",
            table: "UserItemData");

        migrationBuilder.DropColumn(
            name: "WatchlistAddedAt",
            table: "UserItemData");
    }
}
