using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Restaurant.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddedSupplierTablePrefix : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Inventory_Ingredients_Suppliers_SupplierId",
                table: "Inventory_Ingredients");

            migrationBuilder.DropIndex(
                name: "IX_Inventory_Ingredients_SupplierId",
                table: "Inventory_Ingredients");

            migrationBuilder.DropPrimaryKey(
                name: "PK_Suppliers",
                table: "Suppliers");

            migrationBuilder.DropColumn(
                name: "SupplierId",
                table: "Inventory_Ingredients");

            migrationBuilder.DropColumn(
                name: "VknTckn",
                table: "Suppliers");

            migrationBuilder.RenameTable(
                name: "Suppliers",
                newName: "Inventory_Suppliers");

            migrationBuilder.AlterColumn<string>(
                name: "Title",
                table: "Inventory_Suppliers",
                type: "nvarchar(256)",
                maxLength: 256,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "nvarchar(max)");

            migrationBuilder.AlterColumn<bool>(
                name: "IsActive",
                table: "Inventory_Suppliers",
                type: "bit",
                nullable: false,
                defaultValue: true,
                oldClrType: typeof(bool),
                oldType: "bit");

            migrationBuilder.AlterColumn<string>(
                name: "Description",
                table: "Inventory_Suppliers",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "nvarchar(max)",
                oldNullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "Code",
                table: "Inventory_Suppliers",
                type: "nvarchar(64)",
                maxLength: 64,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "nvarchar(max)");

            migrationBuilder.AddColumn<string>(
                name: "IdentityNumber",
                table: "Inventory_Suppliers",
                type: "nvarchar(11)",
                maxLength: 11,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddPrimaryKey(
                name: "PK_Inventory_Suppliers",
                table: "Inventory_Suppliers",
                column: "Id");

            migrationBuilder.CreateIndex(
                name: "IX_Inventory_Ingredients_PreferredSupplierId",
                table: "Inventory_Ingredients",
                column: "PreferredSupplierId");

            migrationBuilder.CreateIndex(
                name: "IX_Inventory_Suppliers_TenantId",
                table: "Inventory_Suppliers",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_Suppliers_Code",
                table: "Inventory_Suppliers",
                column: "Code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Suppliers_IdentityNumber",
                table: "Inventory_Suppliers",
                column: "IdentityNumber");

            migrationBuilder.CreateIndex(
                name: "IX_Suppliers_IsActive",
                table: "Inventory_Suppliers",
                column: "IsActive");

            migrationBuilder.CreateIndex(
                name: "IX_Suppliers_Title",
                table: "Inventory_Suppliers",
                column: "Title");

            migrationBuilder.AddForeignKey(
                name: "FK_Inventory_Ingredients_Inventory_Suppliers_PreferredSupplierId",
                table: "Inventory_Ingredients",
                column: "PreferredSupplierId",
                principalTable: "Inventory_Suppliers",
                principalColumn: "Id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Inventory_Ingredients_Inventory_Suppliers_PreferredSupplierId",
                table: "Inventory_Ingredients");

            migrationBuilder.DropIndex(
                name: "IX_Inventory_Ingredients_PreferredSupplierId",
                table: "Inventory_Ingredients");

            migrationBuilder.DropPrimaryKey(
                name: "PK_Inventory_Suppliers",
                table: "Inventory_Suppliers");

            migrationBuilder.DropIndex(
                name: "IX_Inventory_Suppliers_TenantId",
                table: "Inventory_Suppliers");

            migrationBuilder.DropIndex(
                name: "IX_Suppliers_Code",
                table: "Inventory_Suppliers");

            migrationBuilder.DropIndex(
                name: "IX_Suppliers_IdentityNumber",
                table: "Inventory_Suppliers");

            migrationBuilder.DropIndex(
                name: "IX_Suppliers_IsActive",
                table: "Inventory_Suppliers");

            migrationBuilder.DropIndex(
                name: "IX_Suppliers_Title",
                table: "Inventory_Suppliers");

            migrationBuilder.DropColumn(
                name: "IdentityNumber",
                table: "Inventory_Suppliers");

            migrationBuilder.RenameTable(
                name: "Inventory_Suppliers",
                newName: "Suppliers");

            migrationBuilder.AddColumn<Guid>(
                name: "SupplierId",
                table: "Inventory_Ingredients",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "Title",
                table: "Suppliers",
                type: "nvarchar(max)",
                nullable: false,
                oldClrType: typeof(string),
                oldType: "nvarchar(256)",
                oldMaxLength: 256);

            migrationBuilder.AlterColumn<bool>(
                name: "IsActive",
                table: "Suppliers",
                type: "bit",
                nullable: false,
                oldClrType: typeof(bool),
                oldType: "bit",
                oldDefaultValue: true);

            migrationBuilder.AlterColumn<string>(
                name: "Description",
                table: "Suppliers",
                type: "nvarchar(max)",
                nullable: true,
                oldClrType: typeof(string),
                oldType: "nvarchar(100)",
                oldMaxLength: 100,
                oldNullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "Code",
                table: "Suppliers",
                type: "nvarchar(max)",
                nullable: false,
                oldClrType: typeof(string),
                oldType: "nvarchar(64)",
                oldMaxLength: 64);

            migrationBuilder.AddColumn<string>(
                name: "VknTckn",
                table: "Suppliers",
                type: "nvarchar(max)",
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddPrimaryKey(
                name: "PK_Suppliers",
                table: "Suppliers",
                column: "Id");

            migrationBuilder.CreateIndex(
                name: "IX_Inventory_Ingredients_SupplierId",
                table: "Inventory_Ingredients",
                column: "SupplierId");

            migrationBuilder.AddForeignKey(
                name: "FK_Inventory_Ingredients_Suppliers_SupplierId",
                table: "Inventory_Ingredients",
                column: "SupplierId",
                principalTable: "Suppliers",
                principalColumn: "Id");
        }
    }
}
