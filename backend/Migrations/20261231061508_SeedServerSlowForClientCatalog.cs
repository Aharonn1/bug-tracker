using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MyBackendApi.Migrations
{
    /// <inheritdoc />
    public partial class SeedServerSlowForClientCatalog : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.InsertData(
                table: "ErrorCatalogs",
                columns: new[] { "ErrorCode", "Category", "CreatedAt", "CreatedBy", "HebrewDescription", "ResolutionPlaybook", "RowVersion", "SeverityLevel", "Subsystem", "TenantId", "UpdatedAt", "UpdatedBy" },
                values: new object[] { "SERVER_SLOW_FOR_CLIENT", "Server-Side/Network", new DateTime(2026, 12, 31, 0, 0, 0, 0, DateTimeKind.Utc), null, "השרת שלנו מגיב לאט מאוד או לא מגיב, בזמן שהאינטרנט של הלקוח תקין (Google עונה לו מהר) - מזוהה אוטומטית ע\"י בדיקת החיבור בדפדפן", "1. לבדוק במסך בריאות התשתית את עומס המעבד והזיכרון של השרת ואת עומס המסד באותה שעה. 2. לבדוק אם הייתה העלאת גרסה או הפעלה מחדש באותו זמן. 3. אם מדווח רק משרד אחד, לבדוק חסימה או איטיות בדרך מהמשרד לכתובת השרת (חומת אש, VPN).", null, (byte)3, "BackendApi", "", null, null });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DeleteData(
                table: "ErrorCatalogs",
                keyColumn: "ErrorCode",
                keyValue: "SERVER_SLOW_FOR_CLIENT");
        }
    }
}
