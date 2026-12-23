using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WellheadDynamics.WellStrap.Migrations;

/// <inheritdoc />
public partial class _20261223001034_AddFailurePicksToWellEvents : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<Guid>(
            name: "FailureCauseId",
            table: "WsWellEvents",
            type: "uniqueidentifier",
            nullable: true);

        migrationBuilder.AddColumn<Guid>(
            name: "WhatFailedId",
            table: "WsWellEvents",
            type: "uniqueidentifier",
            nullable: true);

        migrationBuilder.CreateIndex(
            name: "IX_WsWellEvents_FailureCauseId",
            table: "WsWellEvents",
            column: "FailureCauseId");

        migrationBuilder.CreateIndex(
            name: "IX_WsWellEvents_WhatFailedId",
            table: "WsWellEvents",
            column: "WhatFailedId");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "IX_WsWellEvents_FailureCauseId",
            table: "WsWellEvents");

        migrationBuilder.DropIndex(
            name: "IX_WsWellEvents_WhatFailedId",
            table: "WsWellEvents");

        migrationBuilder.DropColumn(
            name: "FailureCauseId",
            table: "WsWellEvents");

        migrationBuilder.DropColumn(
            name: "WhatFailedId",
            table: "WsWellEvents");
    }
}
