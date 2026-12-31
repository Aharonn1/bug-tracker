using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MyBackendApi.Migrations
{
    /// <inheritdoc />
    public partial class AddInternetChecks : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "InternetChecks",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    TenantId = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    UserId = table.Column<int>(type: "int", nullable: false),
                    Provider = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    CheckedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    LatencyMs = table.Column<double>(type: "float", nullable: true),
                    PingAttempts = table.Column<int>(type: "int", nullable: false),
                    PingFailures = table.Column<int>(type: "int", nullable: false),
                    Problem = table.Column<byte>(type: "tinyint", nullable: false),
                    DownloadMbps = table.Column<double>(type: "float", nullable: true),
                    UploadMbps = table.Column<double>(type: "float", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_InternetChecks", x => x.Id);
                });

            migrationBuilder.InsertData(
                table: "ErrorCatalogs",
                columns: new[] { "ErrorCode", "Category", "CreatedAt", "CreatedBy", "HebrewDescription", "ResolutionPlaybook", "RowVersion", "SeverityLevel", "Subsystem", "TenantId", "UpdatedAt", "UpdatedBy" },
                values: new object[] { "INTERNET_PROVIDER_FAULT", "Client-Side/Network", new DateTime(2026, 12, 31, 0, 0, 0, 0, DateTimeKind.Utc), null, "כמה משרדים שונים של אותו ספק אינטרנט איטיים או מתנתקים באותו זמן - כנראה תקלה אצל הספק, לא אצלנו ולא אצל הלקוחות", "1. שם הספק מופיע בהודעת השגיאה, ורשימת המשרדים שנפגעו מופיעה בחלון הזה. 2. לבדוק באתר הספק או בטלפון אם יש תקלה ידועה. 3. לעדכן את המשרדים שהתקלה אצל הספק, כדי שלא יאתחלו ציוד ולא יפתחו פניות. 4. לסגור כשבסקירת משרדים אין יותר בעיות חדשות.", null, (byte)3, "Internet Provider", "", null, null });

            migrationBuilder.CreateIndex(
                name: "IX_InternetChecks_CheckedAt",
                table: "InternetChecks",
                column: "CheckedAt");

            migrationBuilder.CreateIndex(
                name: "IX_InternetChecks_Provider_CheckedAt",
                table: "InternetChecks",
                columns: new[] { "Provider", "CheckedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_InternetChecks_TenantId_CheckedAt",
                table: "InternetChecks",
                columns: new[] { "TenantId", "CheckedAt" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "InternetChecks");

            migrationBuilder.DeleteData(
                table: "ErrorCatalogs",
                keyColumn: "ErrorCode",
                keyValue: "INTERNET_PROVIDER_FAULT");
        }
    }
}
