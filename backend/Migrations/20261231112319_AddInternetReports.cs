using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MyBackendApi.Migrations
{
    /// <inheritdoc />
    public partial class AddInternetReports : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "Automatic",
                table: "InternetChecks",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<double>(
                name: "ExternalLatencyMs",
                table: "InternetChecks",
                type: "float",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "GatewayStatus",
                table: "InternetChecks",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Verdict",
                table: "InternetChecks",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Automatic",
                table: "InternetChecks");

            migrationBuilder.DropColumn(
                name: "ExternalLatencyMs",
                table: "InternetChecks");

            migrationBuilder.DropColumn(
                name: "GatewayStatus",
                table: "InternetChecks");

            migrationBuilder.DropColumn(
                name: "Verdict",
                table: "InternetChecks");
        }
    }
}
