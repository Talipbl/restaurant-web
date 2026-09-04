using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Restaurant.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Remove_ProductOrganizationUnit_Phantom_Relation : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Product_ProductOrganizationUnits_Product_Products_ProductId1",
                table: "Product_ProductOrganizationUnits");

            migrationBuilder.DropIndex(
                name: "IX_Product_ProductOrganizationUnits_ProductId1",
                table: "Product_ProductOrganizationUnits");

            migrationBuilder.DropColumn(
                name: "ProductId1",
                table: "Product_ProductOrganizationUnits");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "ProductId1",
                table: "Product_ProductOrganizationUnits",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Product_ProductOrganizationUnits_ProductId1",
                table: "Product_ProductOrganizationUnits",
                column: "ProductId1");

            migrationBuilder.AddForeignKey(
                name: "FK_Product_ProductOrganizationUnits_Product_Products_ProductId1",
                table: "Product_ProductOrganizationUnits",
                column: "ProductId1",
                principalTable: "Product_Products",
                principalColumn: "Id");
        }
    }
}
