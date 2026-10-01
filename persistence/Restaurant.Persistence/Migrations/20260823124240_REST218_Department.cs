using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Restaurant.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class REST218_Department : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "DepartmentId",
                table: "Product_ProductVariants",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "Product_Departments",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Name = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    IsActive = table.Column<bool>(type: "bit", nullable: false, defaultValue: true),
                    DisplayOrder = table.Column<int>(type: "int", nullable: false, defaultValue: 0),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    OrganizationUnitId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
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
                    table.PrimaryKey("PK_Product_Departments", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Product_ProductVariants_DepartmentId",
                table: "Product_ProductVariants",
                column: "DepartmentId");

            migrationBuilder.CreateIndex(
                name: "IX_Product_Departments_OrganizationUnitId_IsActive_DisplayOrder",
                table: "Product_Departments",
                columns: new[] { "OrganizationUnitId", "IsActive", "DisplayOrder" });

            migrationBuilder.CreateIndex(
                name: "IX_Product_Departments_TenantId_OrganizationUnitId",
                table: "Product_Departments",
                columns: new[] { "TenantId", "OrganizationUnitId" });

            migrationBuilder.AddForeignKey(
                name: "FK_Product_ProductVariants_Product_Departments_DepartmentId",
                table: "Product_ProductVariants",
                column: "DepartmentId",
                principalTable: "Product_Departments",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Product_ProductVariants_Product_Departments_DepartmentId",
                table: "Product_ProductVariants");

            migrationBuilder.DropTable(
                name: "Product_Departments");

            migrationBuilder.DropIndex(
                name: "IX_Product_ProductVariants_DepartmentId",
                table: "Product_ProductVariants");

            migrationBuilder.DropColumn(
                name: "DepartmentId",
                table: "Product_ProductVariants");
        }
    }
}
