using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Restaurant.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class REST219_DayEndReport : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Shared_DayEndReports",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    BusinessDayId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    BusinessDate = table.Column<DateOnly>(type: "date", nullable: false),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    OrganizationUnitId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    GrossRevenue = table.Column<decimal>(type: "decimal(18,4)", precision: 18, scale: 4, nullable: false),
                    VatAmount = table.Column<decimal>(type: "decimal(18,4)", precision: 18, scale: 4, nullable: false),
                    DiscountAmount = table.Column<decimal>(type: "decimal(18,4)", precision: 18, scale: 4, nullable: false),
                    CompAmount = table.Column<decimal>(type: "decimal(18,4)", precision: 18, scale: 4, nullable: false),
                    CompLineCount = table.Column<int>(type: "int", nullable: false),
                    WasteAmount = table.Column<decimal>(type: "decimal(18,4)", precision: 18, scale: 4, nullable: false),
                    WasteLineCount = table.Column<int>(type: "int", nullable: false),
                    NetRevenueAfterDiscount = table.Column<decimal>(type: "decimal(18,4)", precision: 18, scale: 4, nullable: false),
                    NetRevenueExcludingVat = table.Column<decimal>(type: "decimal(18,4)", precision: 18, scale: 4, nullable: false),
                    OrderCount = table.Column<int>(type: "int", nullable: false),
                    CancelledOrderCount = table.Column<int>(type: "int", nullable: false),
                    PaymentBreakdownJson = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    ServiceTypeBreakdownJson = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    SalesChannelBreakdownJson = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    CashSessionCount = table.Column<int>(type: "int", nullable: false),
                    TotalCashDifference = table.Column<decimal>(type: "decimal(18,4)", precision: 18, scale: 4, nullable: false),
                    DepartmentBreakdownJson = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    GeneratedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    GeneratedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RegeneratedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    RegeneratedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    RegenerationCount = table.Column<int>(type: "int", nullable: false),
                    ExtraProperties = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    ConcurrencyStamp = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    CreationTime = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatorId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    LastModificationTime = table.Column<DateTime>(type: "datetime2", nullable: true),
                    LastModifierId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    IsDeleted = table.Column<bool>(type: "bit", nullable: false, defaultValue: false),
                    DeleterId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    DeletionTime = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Shared_DayEndReports", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_DayEndReports_BusinessDayId",
                table: "Shared_DayEndReports",
                column: "BusinessDayId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_DayEndReports_OrganizationUnitId_BusinessDate",
                table: "Shared_DayEndReports",
                columns: new[] { "OrganizationUnitId", "BusinessDate" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Shared_DayEndReports");
        }
    }
}
