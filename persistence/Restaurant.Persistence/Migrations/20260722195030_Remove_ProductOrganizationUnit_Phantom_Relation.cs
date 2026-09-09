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
            // Bu phantom ilişki bazı eski geliştirme şemalarında oluştu, fakat kendisinden önceki
            // migration zinciri ProductId1'i oluşturmuyor. Koşulsuz Drop* çağrıları bu yüzden temiz
            // bir BranchBox veritabanının ilk migration çalışmasını durduruyordu.
            migrationBuilder.Sql(
                """
                IF OBJECT_ID(N'[dbo].[Product_ProductOrganizationUnits]', N'U') IS NOT NULL
                BEGIN
                    IF EXISTS (
                        SELECT 1
                        FROM sys.foreign_keys
                        WHERE [name] = N'FK_Product_ProductOrganizationUnits_Product_Products_ProductId1'
                          AND [parent_object_id] = OBJECT_ID(N'[dbo].[Product_ProductOrganizationUnits]'))
                    BEGIN
                        ALTER TABLE [dbo].[Product_ProductOrganizationUnits]
                            DROP CONSTRAINT [FK_Product_ProductOrganizationUnits_Product_Products_ProductId1];
                    END;

                    IF EXISTS (
                        SELECT 1
                        FROM sys.indexes
                        WHERE [name] = N'IX_Product_ProductOrganizationUnits_ProductId1'
                          AND [object_id] = OBJECT_ID(N'[dbo].[Product_ProductOrganizationUnits]'))
                    BEGIN
                        DROP INDEX [IX_Product_ProductOrganizationUnits_ProductId1]
                            ON [dbo].[Product_ProductOrganizationUnits];
                    END;

                    IF COL_LENGTH(N'dbo.Product_ProductOrganizationUnits', N'ProductId1') IS NOT NULL
                    BEGIN
                        ALTER TABLE [dbo].[Product_ProductOrganizationUnits] DROP COLUMN [ProductId1];
                    END;
                END;
                """);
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
