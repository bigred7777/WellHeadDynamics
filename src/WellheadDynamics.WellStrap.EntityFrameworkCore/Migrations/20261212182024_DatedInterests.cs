using System;
using Microsoft.EntityFrameworkCore.Migrations;
using WellheadDynamics.WellStrap.EntityFrameworkCore;

#nullable disable

namespace WellheadDynamics.WellStrap.Migrations;

/// <inheritdoc />
public partial class _20261212182024_DatedInterests : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "WsCompletionInterests",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                CompletionId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                EffectiveDate = table.Column<DateOnly>(type: "date", nullable: false),
                Working = table.Column<decimal>(type: "decimal(9,8)", precision: 9, scale: 8, nullable: true),
                NetOil = table.Column<decimal>(type: "decimal(9,8)", precision: 9, scale: 8, nullable: true),
                NetGas = table.Column<decimal>(type: "decimal(9,8)", precision: 9, scale: 8, nullable: true),
                Comments = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: true),
                CreationTime = table.Column<DateTime>(type: "datetime2", nullable: false),
                CreatorId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                LastModificationTime = table.Column<DateTime>(type: "datetime2", nullable: true),
                LastModifierId = table.Column<Guid>(type: "uniqueidentifier", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_WsCompletionInterests", x => x.Id);
                table.ForeignKey(
                    name: "FK_WsCompletionInterests_WsCompletions_CompletionId",
                    column: x => x.CompletionId,
                    principalTable: "WsCompletions",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_WsCompletionInterests_CompletionId_EffectiveDate",
            table: "WsCompletionInterests",
            columns: new[] { "CompletionId", "EffectiveDate" },
            unique: true);

        // The order matters: the entries are made from the three columns before the columns go.
        migrationBuilder.Sql(InterestUpgradeSql.Move("NEWID()"));

        migrationBuilder.DropColumn(
            name: "NetGasInterest",
            table: "WsCompletions");

        migrationBuilder.DropColumn(
            name: "NetOilInterest",
            table: "WsCompletions");

        migrationBuilder.DropColumn(
            name: "WorkingInterest",
            table: "WsCompletions");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<decimal>(
            name: "NetGasInterest",
            table: "WsCompletions",
            type: "decimal(9,8)",
            precision: 9,
            scale: 8,
            nullable: true);

        migrationBuilder.AddColumn<decimal>(
            name: "NetOilInterest",
            table: "WsCompletions",
            type: "decimal(9,8)",
            precision: 9,
            scale: 8,
            nullable: true);

        migrationBuilder.AddColumn<decimal>(
            name: "WorkingInterest",
            table: "WsCompletions",
            type: "decimal(9,8)",
            precision: 9,
            scale: 8,
            nullable: true);

        // Each completion's latest entry goes back into the columns before the entries go.
        migrationBuilder.Sql(InterestUpgradeSql.MoveBack);

        migrationBuilder.DropTable(
            name: "WsCompletionInterests");
    }
}
