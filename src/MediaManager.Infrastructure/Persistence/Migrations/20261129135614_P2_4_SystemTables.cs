using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MediaManager.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261129135614_P2_4_SystemTables : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "AuditLog",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "TEXT", nullable: false),
                Timestamp = table.Column<DateTime>(type: "TEXT", nullable: false),
                UserId = table.Column<Guid>(type: "TEXT", nullable: true),
                Actor = table.Column<int>(type: "INTEGER", nullable: false),
                Action = table.Column<string>(type: "TEXT", maxLength: 100, nullable: false),
                TargetType = table.Column<string>(type: "TEXT", maxLength: 50, nullable: true),
                TargetId = table.Column<string>(type: "TEXT", maxLength: 64, nullable: true),
                IpAddress = table.Column<string>(type: "TEXT", maxLength: 45, nullable: true),
                DetailsJson = table.Column<string>(type: "TEXT", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_AuditLog", x => x.Id);
            });

        migrationBuilder.CreateTable(
            name: "BackgroundJob",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "TEXT", nullable: false),
                Kind = table.Column<int>(type: "INTEGER", nullable: false),
                Status = table.Column<int>(type: "INTEGER", nullable: false),
                Priority = table.Column<int>(type: "INTEGER", nullable: false),
                TargetId = table.Column<Guid>(type: "TEXT", nullable: true),
                PayloadJson = table.Column<string>(type: "TEXT", nullable: true),
                ParentJobId = table.Column<Guid>(type: "TEXT", nullable: true),
                Progress = table.Column<double>(type: "REAL", nullable: false),
                ProgressText = table.Column<string>(type: "TEXT", nullable: true),
                Attempt = table.Column<int>(type: "INTEGER", nullable: false),
                MaxAttempts = table.Column<int>(type: "INTEGER", nullable: false),
                CreatedAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                StartedAt = table.Column<DateTime>(type: "TEXT", nullable: true),
                CompletedAt = table.Column<DateTime>(type: "TEXT", nullable: true),
                Error = table.Column<string>(type: "TEXT", nullable: true),
                RequestedByUserId = table.Column<Guid>(type: "TEXT", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_BackgroundJob", x => x.Id);
                table.ForeignKey(
                    name: "FK_BackgroundJob_BackgroundJob_ParentJobId",
                    column: x => x.ParentJobId,
                    principalTable: "BackgroundJob",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "ServerSetting",
            columns: table => new
            {
                Key = table.Column<string>(type: "TEXT", maxLength: 100, nullable: false),
                ValueJson = table.Column<string>(type: "TEXT", nullable: false),
                UpdatedAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                UpdatedByUserId = table.Column<Guid>(type: "TEXT", nullable: true),
                Version = table.Column<int>(type: "INTEGER", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ServerSetting", x => x.Key);
            });

        migrationBuilder.CreateIndex(
            name: "IX_AuditLog_Action",
            table: "AuditLog",
            column: "Action");

        migrationBuilder.CreateIndex(
            name: "IX_AuditLog_Timestamp",
            table: "AuditLog",
            column: "Timestamp",
            descending: new bool[0]);

        migrationBuilder.CreateIndex(
            name: "IX_AuditLog_UserId_Timestamp",
            table: "AuditLog",
            columns: new[] { "UserId", "Timestamp" },
            descending: new[] { false, true });

        migrationBuilder.CreateIndex(
            name: "IX_BackgroundJob_Kind_TargetId",
            table: "BackgroundJob",
            columns: new[] { "Kind", "TargetId" });

        migrationBuilder.CreateIndex(
            name: "IX_BackgroundJob_ParentJobId",
            table: "BackgroundJob",
            column: "ParentJobId");

        migrationBuilder.CreateIndex(
            name: "IX_BackgroundJob_Status_Priority_CreatedAt",
            table: "BackgroundJob",
            columns: new[] { "Status", "Priority", "CreatedAt" });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "AuditLog");

        migrationBuilder.DropTable(
            name: "BackgroundJob");

        migrationBuilder.DropTable(
            name: "ServerSetting");
    }
}
