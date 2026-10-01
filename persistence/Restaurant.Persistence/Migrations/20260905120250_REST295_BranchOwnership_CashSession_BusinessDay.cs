using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Restaurant.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class REST295_BranchOwnership_CashSession_BusinessDay : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "OwnerOrganizationUnitId",
                table: "Shared_CashSessions",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "OwnershipAcquiredAt",
                table: "Shared_CashSessions",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "OwnershipVersion",
                table: "Shared_CashSessions",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.AddColumn<Guid>(
                name: "OwnerOrganizationUnitId",
                table: "Shared_BusinessDays",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "OwnershipAcquiredAt",
                table: "Shared_BusinessDays",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "OwnershipVersion",
                table: "Shared_BusinessDays",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.CreateIndex(
                name: "IX_CashSessions_TenantId_OwnerOrganizationUnitId_Status",
                table: "Shared_CashSessions",
                columns: new[] { "TenantId", "OwnerOrganizationUnitId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_BusinessDays_TenantId_OwnerOrganizationUnitId_Status",
                table: "Shared_BusinessDays",
                columns: new[] { "TenantId", "OwnerOrganizationUnitId", "Status" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_CashSessions_TenantId_OwnerOrganizationUnitId_Status",
                table: "Shared_CashSessions");

            migrationBuilder.DropIndex(
                name: "IX_BusinessDays_TenantId_OwnerOrganizationUnitId_Status",
                table: "Shared_BusinessDays");

            migrationBuilder.DropColumn(
                name: "OwnerOrganizationUnitId",
                table: "Shared_CashSessions");

            migrationBuilder.DropColumn(
                name: "OwnershipAcquiredAt",
                table: "Shared_CashSessions");

            migrationBuilder.DropColumn(
                name: "OwnershipVersion",
                table: "Shared_CashSessions");

            migrationBuilder.DropColumn(
                name: "OwnerOrganizationUnitId",
                table: "Shared_BusinessDays");

            migrationBuilder.DropColumn(
                name: "OwnershipAcquiredAt",
                table: "Shared_BusinessDays");

            migrationBuilder.DropColumn(
                name: "OwnershipVersion",
                table: "Shared_BusinessDays");
        }
    }
}
