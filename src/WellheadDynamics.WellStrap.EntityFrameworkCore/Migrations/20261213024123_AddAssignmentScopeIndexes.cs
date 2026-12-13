using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WellheadDynamics.WellStrap.Migrations;

/// <inheritdoc />
public partial class _20261213024123_AddAssignmentScopeIndexes : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateIndex(
            name: "IX_WsCompletionAssignments_TenantId_BatteryId_CompletionId_EffectiveDate",
            table: "WsCompletionAssignments",
            columns: new[] { "TenantId", "BatteryId", "CompletionId", "EffectiveDate" });

        migrationBuilder.CreateIndex(
            name: "IX_WsCompletionAssignments_TenantId_ForemanId_CompletionId_EffectiveDate",
            table: "WsCompletionAssignments",
            columns: new[] { "TenantId", "ForemanId", "CompletionId", "EffectiveDate" });

        migrationBuilder.CreateIndex(
            name: "IX_WsCompletionAssignments_TenantId_RouteId_CompletionId_EffectiveDate",
            table: "WsCompletionAssignments",
            columns: new[] { "TenantId", "RouteId", "CompletionId", "EffectiveDate" });

        migrationBuilder.CreateIndex(
            name: "IX_WsCompletionAssignments_TenantId_SuperintendentId_CompletionId_EffectiveDate",
            table: "WsCompletionAssignments",
            columns: new[] { "TenantId", "SuperintendentId", "CompletionId", "EffectiveDate" });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "IX_WsCompletionAssignments_TenantId_BatteryId_CompletionId_EffectiveDate",
            table: "WsCompletionAssignments");

        migrationBuilder.DropIndex(
            name: "IX_WsCompletionAssignments_TenantId_ForemanId_CompletionId_EffectiveDate",
            table: "WsCompletionAssignments");

        migrationBuilder.DropIndex(
            name: "IX_WsCompletionAssignments_TenantId_RouteId_CompletionId_EffectiveDate",
            table: "WsCompletionAssignments");

        migrationBuilder.DropIndex(
            name: "IX_WsCompletionAssignments_TenantId_SuperintendentId_CompletionId_EffectiveDate",
            table: "WsCompletionAssignments");
    }
}
