using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Restaurant.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class REST305_OfflineCashSessionClosingSnapshot : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "ClosingCardAmount",
                table: "Shared_CashSessions",
                type: "decimal(18,4)",
                precision: 18,
                scale: 4,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "ClosingCashAmount",
                table: "Shared_CashSessions",
                type: "decimal(18,4)",
                precision: 18,
                scale: 4,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "ClosingCashInMovementsTotal",
                table: "Shared_CashSessions",
                type: "decimal(18,4)",
                precision: 18,
                scale: 4,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "ClosingCashOutMovementsTotal",
                table: "Shared_CashSessions",
                type: "decimal(18,4)",
                precision: 18,
                scale: 4,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "ClosingCashTipTotal",
                table: "Shared_CashSessions",
                type: "decimal(18,4)",
                precision: 18,
                scale: 4,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "ClosingMealCardAmount",
                table: "Shared_CashSessions",
                type: "decimal(18,4)",
                precision: 18,
                scale: 4,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "ClosingOtherAmount",
                table: "Shared_CashSessions",
                type: "decimal(18,4)",
                precision: 18,
                scale: 4,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "ClosingTipsCountTowardCash",
                table: "Shared_CashSessions",
                type: "bit",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ClosingCardAmount",
                table: "Shared_CashSessions");

            migrationBuilder.DropColumn(
                name: "ClosingCashAmount",
                table: "Shared_CashSessions");

            migrationBuilder.DropColumn(
                name: "ClosingCashInMovementsTotal",
                table: "Shared_CashSessions");

            migrationBuilder.DropColumn(
                name: "ClosingCashOutMovementsTotal",
                table: "Shared_CashSessions");

            migrationBuilder.DropColumn(
                name: "ClosingCashTipTotal",
                table: "Shared_CashSessions");

            migrationBuilder.DropColumn(
                name: "ClosingMealCardAmount",
                table: "Shared_CashSessions");

            migrationBuilder.DropColumn(
                name: "ClosingOtherAmount",
                table: "Shared_CashSessions");

            migrationBuilder.DropColumn(
                name: "ClosingTipsCountTowardCash",
                table: "Shared_CashSessions");
        }
    }
}
