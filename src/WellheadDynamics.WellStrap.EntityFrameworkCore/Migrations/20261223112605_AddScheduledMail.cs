using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WellheadDynamics.WellStrap.Migrations;

/// <inheritdoc />
public partial class _20261223112605_AddScheduledMail : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "WsMailSends",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                ScheduledMailId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                UserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                What = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: false),
                Slot = table.Column<DateTime>(type: "datetime2", nullable: true),
                AtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                Outcome = table.Column<int>(type: "int", nullable: false),
                Note = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                CreationTime = table.Column<DateTime>(type: "datetime2", nullable: false),
                CreatorId = table.Column<Guid>(type: "uniqueidentifier", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_WsMailSends", x => x.Id);
            });

        migrationBuilder.CreateTable(
            name: "WsScheduledMails",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                UserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                Kind = table.Column<int>(type: "int", nullable: false),
                ReportKey = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: true),
                OperatorId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                LeaseId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                BatteryId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                RouteId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                ForemanId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                SuperintendentId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                WellId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                RecordId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                Option = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: true),
                Frequency = table.Column<int>(type: "int", nullable: false),
                Hour = table.Column<int>(type: "int", nullable: false),
                Days = table.Column<int>(type: "int", nullable: false),
                SkipEmpty = table.Column<bool>(type: "bit", nullable: false),
                DealtWithThrough = table.Column<DateTime>(type: "datetime2", nullable: true),
                RetryOf = table.Column<DateTime>(type: "datetime2", nullable: true),
                RetryNotBefore = table.Column<DateTime>(type: "datetime2", nullable: true),
                ExtraProperties = table.Column<string>(type: "nvarchar(max)", nullable: false),
                ConcurrencyStamp = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                CreationTime = table.Column<DateTime>(type: "datetime2", nullable: false),
                CreatorId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                LastModificationTime = table.Column<DateTime>(type: "datetime2", nullable: true),
                LastModifierId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                IsDeleted = table.Column<bool>(type: "bit", nullable: false, defaultValue: false),
                DeleterId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                DeletionTime = table.Column<DateTime>(type: "datetime2", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_WsScheduledMails", x => x.Id);
            });

        migrationBuilder.CreateIndex(
            name: "IX_WsMailSends_ScheduledMailId_AtUtc",
            table: "WsMailSends",
            columns: new[] { "ScheduledMailId", "AtUtc" });

        migrationBuilder.CreateIndex(
            name: "IX_WsMailSends_TenantId_AtUtc",
            table: "WsMailSends",
            columns: new[] { "TenantId", "AtUtc" });

        migrationBuilder.CreateIndex(
            name: "IX_WsScheduledMails_TenantId_UserId",
            table: "WsScheduledMails",
            columns: new[] { "TenantId", "UserId" });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "WsMailSends");

        migrationBuilder.DropTable(
            name: "WsScheduledMails");
    }
}
