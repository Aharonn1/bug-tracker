using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MyBackendApi.Migrations
{
    /// <inheritdoc />
    public partial class AddIncidentLastOpenedAt : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "LastOpenedAt",
                table: "SystemErrorIncidents",
                type: "datetime2",
                nullable: false,
                // הקוד הישן ממשיך לרוץ בין המיגרציה לדיפלוי ולא ממלא את העמודה
                defaultValueSql: "SYSUTCDATETIME()");

            // EXEC כדי שהסקריפט האידמפוטנטי יתקמפל גם לפני שהעמודה קיימת
            migrationBuilder.Sql("EXEC(N'UPDATE [SystemErrorIncidents] SET [LastOpenedAt] = [CreatedAt]')");

            migrationBuilder.CreateIndex(
                name: "IX_SystemErrorIncidents_Tenant_LastOpenedAt",
                table: "SystemErrorIncidents",
                columns: new[] { "TenantId", "LastOpenedAt" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_SystemErrorIncidents_Tenant_LastOpenedAt",
                table: "SystemErrorIncidents");

            migrationBuilder.DropColumn(
                name: "LastOpenedAt",
                table: "SystemErrorIncidents");
        }
    }
}
