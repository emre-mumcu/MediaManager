using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MediaManager.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261130122852_P5_5_Invitations : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "Invitation",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "TEXT", nullable: false),
                CodeHash = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false),
                Role = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false),
                CreatedByUserId = table.Column<Guid>(type: "TEXT", nullable: false),
                ManagedByUserId = table.Column<Guid>(type: "TEXT", nullable: true),
                LibraryIdsJson = table.Column<string>(type: "TEXT", nullable: false),
                MaxContentRatingAge = table.Column<int>(type: "INTEGER", nullable: true),
                HideUnratedContent = table.Column<bool>(type: "INTEGER", nullable: false),
                CreatedAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                ExpiresAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                UsedAt = table.Column<DateTime>(type: "TEXT", nullable: true),
                UsedByUserId = table.Column<Guid>(type: "TEXT", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Invitation", x => x.Id);
                table.ForeignKey(
                    name: "FK_Invitation_AspNetUsers_CreatedByUserId",
                    column: x => x.CreatedByUserId,
                    principalTable: "AspNetUsers",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_Invitation_AspNetUsers_ManagedByUserId",
                    column: x => x.ManagedByUserId,
                    principalTable: "AspNetUsers",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_Invitation_AspNetUsers_UsedByUserId",
                    column: x => x.UsedByUserId,
                    principalTable: "AspNetUsers",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.SetNull);
            });

        migrationBuilder.CreateIndex(
            name: "IX_Invitation_CodeHash",
            table: "Invitation",
            column: "CodeHash",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_Invitation_CreatedByUserId",
            table: "Invitation",
            column: "CreatedByUserId");

        migrationBuilder.CreateIndex(
            name: "IX_Invitation_ManagedByUserId",
            table: "Invitation",
            column: "ManagedByUserId");

        migrationBuilder.CreateIndex(
            name: "IX_Invitation_UsedByUserId",
            table: "Invitation",
            column: "UsedByUserId");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "Invitation");
    }
}
