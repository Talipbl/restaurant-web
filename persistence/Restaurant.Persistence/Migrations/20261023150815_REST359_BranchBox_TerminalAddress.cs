using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Restaurant.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class REST359_BranchBox_TerminalAddress : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "ReportedLanAddresses",
                table: "Devices_BranchBoxes",
                type: "nvarchar(256)",
                maxLength: 256,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ReportedLanPort",
                table: "Devices_BranchBoxes",
                type: "int",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ReportedLanAddresses",
                table: "Devices_BranchBoxes");

            migrationBuilder.DropColumn(
                name: "ReportedLanPort",
                table: "Devices_BranchBoxes");
        }
    }
}
