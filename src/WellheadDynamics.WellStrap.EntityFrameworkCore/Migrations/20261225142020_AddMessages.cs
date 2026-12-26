using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WellheadDynamics.WellStrap.Migrations;

/// <inheritdoc />
public partial class _20261225142020_AddMessages : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "WsConversations",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                LowUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                HighUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                LowReadThroughUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                HighReadThroughUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                LastMessageUtc = table.Column<DateTime>(type: "datetime2", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_WsConversations", x => x.Id);
            });

        migrationBuilder.CreateTable(
            name: "WsMessages",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                ConversationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                SenderId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                Text = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: false),
                SentUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_WsMessages", x => x.Id);
            });

        migrationBuilder.CreateTable(
            name: "WsSupportConversations",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                CustomerTenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                CustomerUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                PersonName = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: false),
                OrganizationName = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: false),
                RolesText = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: false),
                Address = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: false),
                PersonReadThroughUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                LastMessageUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                WaitingSinceUtc = table.Column<DateTime>(type: "datetime2", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_WsSupportConversations", x => x.Id);
            });

        migrationBuilder.CreateTable(
            name: "WsSupportMessages",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                ConversationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                FromSupport = table.Column<bool>(type: "bit", nullable: false),
                SenderId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                SenderFirstName = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: true),
                Text = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: false),
                SentUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_WsSupportMessages", x => x.Id);
            });

        migrationBuilder.CreateTable(
            name: "WsSupportReads",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                ConversationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                HostUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                ReadThroughUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_WsSupportReads", x => x.Id);
            });

        migrationBuilder.CreateIndex(
            name: "IX_WsConversations_TenantId_HighUserId",
            table: "WsConversations",
            columns: new[] { "TenantId", "HighUserId" });

        migrationBuilder.CreateIndex(
            name: "IX_WsConversations_TenantId_LowUserId_HighUserId",
            table: "WsConversations",
            columns: new[] { "TenantId", "LowUserId", "HighUserId" },
            unique: true,
            filter: "[TenantId] IS NOT NULL");

        migrationBuilder.CreateIndex(
            name: "IX_WsMessages_ConversationId_SentUtc",
            table: "WsMessages",
            columns: new[] { "ConversationId", "SentUtc" });

        migrationBuilder.CreateIndex(
            name: "IX_WsMessages_SenderId_SentUtc",
            table: "WsMessages",
            columns: new[] { "SenderId", "SentUtc" });

        migrationBuilder.CreateIndex(
            name: "IX_WsSupportConversations_CustomerTenantId_CustomerUserId",
            table: "WsSupportConversations",
            columns: new[] { "CustomerTenantId", "CustomerUserId" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_WsSupportConversations_WaitingSinceUtc",
            table: "WsSupportConversations",
            column: "WaitingSinceUtc");

        migrationBuilder.CreateIndex(
            name: "IX_WsSupportMessages_ConversationId_SentUtc",
            table: "WsSupportMessages",
            columns: new[] { "ConversationId", "SentUtc" });

        migrationBuilder.CreateIndex(
            name: "IX_WsSupportMessages_SenderId_SentUtc",
            table: "WsSupportMessages",
            columns: new[] { "SenderId", "SentUtc" });

        migrationBuilder.CreateIndex(
            name: "IX_WsSupportReads_ConversationId_HostUserId",
            table: "WsSupportReads",
            columns: new[] { "ConversationId", "HostUserId" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_WsSupportReads_HostUserId",
            table: "WsSupportReads",
            column: "HostUserId");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "WsConversations");

        migrationBuilder.DropTable(
            name: "WsMessages");

        migrationBuilder.DropTable(
            name: "WsSupportConversations");

        migrationBuilder.DropTable(
            name: "WsSupportMessages");

        migrationBuilder.DropTable(
            name: "WsSupportReads");
    }
}
