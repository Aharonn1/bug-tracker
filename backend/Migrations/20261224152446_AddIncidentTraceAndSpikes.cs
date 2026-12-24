using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MyBackendApi.Migrations
{
    /// <inheritdoc />
    public partial class AddIncidentTraceAndSpikes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "LastSpikeAt",
                table: "SystemErrorIncidents",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "LastTraceId",
                table: "SystemErrorIncidents",
                type: "nvarchar(32)",
                maxLength: 32,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "IncidentHourlyCounts",
                columns: table => new
                {
                    IncidentId = table.Column<long>(type: "bigint", nullable: false),
                    HourStart = table.Column<DateTime>(type: "datetime2", nullable: false),
                    Count = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_IncidentHourlyCounts", x => new { x.IncidentId, x.HourStart });
                    table.ForeignKey(
                        name: "FK_IncidentHourlyCounts_SystemErrorIncidents_IncidentId",
                        column: x => x.IncidentId,
                        principalTable: "SystemErrorIncidents",
                        principalColumn: "IncidentId",
                        onDelete: ReferentialAction.Cascade);
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "IncidentHourlyCounts");

            migrationBuilder.DropColumn(
                name: "LastSpikeAt",
                table: "SystemErrorIncidents");

            migrationBuilder.DropColumn(
                name: "LastTraceId",
                table: "SystemErrorIncidents");
        }
    }
}
