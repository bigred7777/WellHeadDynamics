using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WellheadDynamics.WellStrap.Migrations;

/// <inheritdoc />
public partial class _20261223144952_AddWellImports : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "WsWellImports",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                FileName = table.Column<string>(type: "nvarchar(260)", maxLength: 260, nullable: false),
                AtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                Wells = table.Column<int>(type: "int", nullable: false),
                Operators = table.Column<int>(type: "int", nullable: false),
                Leases = table.Column<int>(type: "int", nullable: false),
                Batteries = table.Column<int>(type: "int", nullable: false),
                Fields = table.Column<int>(type: "int", nullable: false),
                Routes = table.Column<int>(type: "int", nullable: false),
                Foremen = table.Column<int>(type: "int", nullable: false),
                AlreadyHere = table.Column<int>(type: "int", nullable: false),
                ExtraProperties = table.Column<string>(type: "nvarchar(max)", nullable: false),
                ConcurrencyStamp = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                CreationTime = table.Column<DateTime>(type: "datetime2", nullable: false),
                CreatorId = table.Column<Guid>(type: "uniqueidentifier", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_WsWellImports", x => x.Id);
            });

        migrationBuilder.CreateIndex(
            name: "IX_WsWellImports_TenantId_AtUtc",
            table: "WsWellImports",
            columns: new[] { "TenantId", "AtUtc" });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "WsWellImports");
    }
}
