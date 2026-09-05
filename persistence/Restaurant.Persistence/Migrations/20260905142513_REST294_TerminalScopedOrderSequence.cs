using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Restaurant.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class REST294_TerminalScopedOrderSequence : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_OrderSequences_OrganizationUnitId_SequenceDate",
                table: "Order_OrderSequences");

            migrationBuilder.AddColumn<Guid>(
                name: "TerminalId",
                table: "Order_OrderSequences",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "OrderNumber",
                table: "Order_Orders",
                type: "nvarchar(64)",
                maxLength: 64,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "nvarchar(40)",
                oldMaxLength: 40);

            migrationBuilder.AddColumn<Guid>(
                name: "TerminalId",
                table: "Order_Orders",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_OrderSequences_OrganizationUnitId_TerminalId_SequenceDate",
                table: "Order_OrderSequences",
                columns: new[] { "OrganizationUnitId", "TerminalId", "SequenceDate" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_OrderSequences_OrganizationUnitId_TerminalId_SequenceDate",
                table: "Order_OrderSequences");

            migrationBuilder.DropColumn(
                name: "TerminalId",
                table: "Order_OrderSequences");

            migrationBuilder.DropColumn(
                name: "TerminalId",
                table: "Order_Orders");

            migrationBuilder.AlterColumn<string>(
                name: "OrderNumber",
                table: "Order_Orders",
                type: "nvarchar(40)",
                maxLength: 40,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "nvarchar(64)",
                oldMaxLength: 64);

            migrationBuilder.CreateIndex(
                name: "IX_OrderSequences_OrganizationUnitId_SequenceDate",
                table: "Order_OrderSequences",
                columns: new[] { "OrganizationUnitId", "SequenceDate" },
                unique: true);
        }
    }
}
