using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MyBackendApi.Migrations
{
    /// <inheritdoc />
    public partial class ReplaceDigestSummaryWithItems : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Drop+add (לא Rename) בכוונה: הערכים הקיימים ב-CriticalSummaryHe הם
            // פסקת-טקסט חופשית, לא JSON - אם היו "עוברים" ישירות ל-ItemsJson
            // תחת אותו שם-עמודה, GetAllAsync/GetLatestAsync היו נכשלים בניסיון
            // ה-JsonSerializer.Deserialize על הטקסט הישן. הטבלה כמעט ריקה
            // בפרודקשן (1-2 שורות-בדיקה בלבד) אז אין צורך לשמר את הנתונים
            migrationBuilder.DropColumn(
                name: "CriticalSummaryHe",
                table: "ClaudeCodeDigests");

            migrationBuilder.AddColumn<string>(
                name: "ItemsJson",
                table: "ClaudeCodeDigests",
                type: "nvarchar(max)",
                nullable: false,
                defaultValue: "");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ItemsJson",
                table: "ClaudeCodeDigests");

            migrationBuilder.AddColumn<string>(
                name: "CriticalSummaryHe",
                table: "ClaudeCodeDigests",
                type: "nvarchar(max)",
                nullable: false,
                defaultValue: "");
        }
    }
}
