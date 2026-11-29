using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MediaManager.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261129225302_P5_3_UserForeignKeys : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateIndex(
            name: "IX_BackgroundJob_RequestedByUserId",
            table: "BackgroundJob",
            column: "RequestedByUserId");

        migrationBuilder.AddForeignKey(
            name: "FK_AuditLog_AspNetUsers_UserId",
            table: "AuditLog",
            column: "UserId",
            principalTable: "AspNetUsers",
            principalColumn: "Id",
            onDelete: ReferentialAction.SetNull);

        migrationBuilder.AddForeignKey(
            name: "FK_BackgroundJob_AspNetUsers_RequestedByUserId",
            table: "BackgroundJob",
            column: "RequestedByUserId",
            principalTable: "AspNetUsers",
            principalColumn: "Id",
            onDelete: ReferentialAction.SetNull);

        migrationBuilder.AddForeignKey(
            name: "FK_UserItemData_AspNetUsers_UserId",
            table: "UserItemData",
            column: "UserId",
            principalTable: "AspNetUsers",
            principalColumn: "Id",
            onDelete: ReferentialAction.Cascade);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "FK_AuditLog_AspNetUsers_UserId",
            table: "AuditLog");

        migrationBuilder.DropForeignKey(
            name: "FK_BackgroundJob_AspNetUsers_RequestedByUserId",
            table: "BackgroundJob");

        migrationBuilder.DropForeignKey(
            name: "FK_UserItemData_AspNetUsers_UserId",
            table: "UserItemData");

        migrationBuilder.DropIndex(
            name: "IX_BackgroundJob_RequestedByUserId",
            table: "BackgroundJob");
    }
}
