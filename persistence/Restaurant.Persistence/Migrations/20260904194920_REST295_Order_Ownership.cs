using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Restaurant.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class REST295_Order_Ownership : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "OwnerOrganizationUnitId",
                table: "Order_Orders",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "OwnershipAcquiredAt",
                table: "Order_Orders",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "OwnershipVersion",
                table: "Order_Orders",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.CreateTable(
                name: "Order_OrderOwnershipTransfers",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    OrganizationUnitId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    OrderId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    FromOwnerOrganizationUnitId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    ToOwnerOrganizationUnitId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    FromOwnershipVersion = table.Column<long>(type: "bigint", nullable: false),
                    ToOwnershipVersion = table.Column<long>(type: "bigint", nullable: false),
                    Kind = table.Column<int>(type: "int", nullable: false),
                    OccurredAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    TransferredByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Reason = table.Column<string>(type: "nvarchar(512)", maxLength: 512, nullable: false),
                    CorrelationId = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: true),
                    ExtraProperties = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    ConcurrencyStamp = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    CreationTime = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatorId = table.Column<Guid>(type: "uniqueidentifier", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Order_OrderOwnershipTransfers", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Order_OrderOwnershipTransfers_Order_Orders_OrderId",
                        column: x => x.OrderId,
                        principalTable: "Order_Orders",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Orders_TenantId_OwnerOrganizationUnitId_Status",
                table: "Order_Orders",
                columns: new[] { "TenantId", "OwnerOrganizationUnitId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_Order_OrderOwnershipTransfers_OrderId",
                table: "Order_OrderOwnershipTransfers",
                column: "OrderId");

            migrationBuilder.CreateIndex(
                name: "IX_Order_OrderOwnershipTransfers_TenantId",
                table: "Order_OrderOwnershipTransfers",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_OrderOwnershipTransfers_TenantId_OrganizationUnitId_OrderId",
                table: "Order_OrderOwnershipTransfers",
                columns: new[] { "TenantId", "OrganizationUnitId", "OrderId" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Order_OrderOwnershipTransfers");

            migrationBuilder.DropIndex(
                name: "IX_Orders_TenantId_OwnerOrganizationUnitId_Status",
                table: "Order_Orders");

            migrationBuilder.DropColumn(
                name: "OwnerOrganizationUnitId",
                table: "Order_Orders");

            migrationBuilder.DropColumn(
                name: "OwnershipAcquiredAt",
                table: "Order_Orders");

            migrationBuilder.DropColumn(
                name: "OwnershipVersion",
                table: "Order_Orders");
        }
    }
}
