using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Restaurant.Persistence.Migrations
{
    /// <summary>
    /// bkz. REST-320 - <c>StockTransaction.Ingredient</c> ilişkisinin ters navigasyonu
    /// (<c>Ingredient.StockTransactions</c>) açıkça bağlandı; EF'in convention ile keşfettiği
    /// İKİNCİ ilişki ve onun gölge <c>IngredientId1</c> yabancı anahtarı modelden kalktı.
    ///
    /// <para>
    /// <b>Koşullu yazıldı.</b> Kolon modelde ilk migration'dan beri vardı ama onu üreten bir
    /// migration YOK: mevcut veritabanlarında elle oluşmuş, migration'larla kurulan temiz bir
    /// veritabanında ise hiç yok. Koşulsuz <c>DROP</c> temiz kurulumda patlardı — ki kutu
    /// veritabanı tam olarak öyle kuruluyor.
    /// </para>
    /// </summary>
    public partial class REST320_StockTransaction_Ingredient_Relationship : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(@"
IF EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = N'FK_Inventory_StockTransactions_Inventory_Ingredients_IngredientId1')
    ALTER TABLE [Inventory_StockTransactions] DROP CONSTRAINT [FK_Inventory_StockTransactions_Inventory_Ingredients_IngredientId1];");

            migrationBuilder.Sql(@"
IF EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_Inventory_StockTransactions_IngredientId1'
           AND object_id = OBJECT_ID(N'[Inventory_StockTransactions]'))
    DROP INDEX [IX_Inventory_StockTransactions_IngredientId1] ON [Inventory_StockTransactions];");

            migrationBuilder.Sql(@"
IF EXISTS (SELECT 1 FROM sys.columns WHERE name = N'IngredientId1'
           AND object_id = OBJECT_ID(N'[Inventory_StockTransactions]'))
    ALTER TABLE [Inventory_StockTransactions] DROP COLUMN [IngredientId1];");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "IngredientId1",
                table: "Inventory_StockTransactions",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Inventory_StockTransactions_IngredientId1",
                table: "Inventory_StockTransactions",
                column: "IngredientId1");

            migrationBuilder.AddForeignKey(
                name: "FK_Inventory_StockTransactions_Inventory_Ingredients_IngredientId1",
                table: "Inventory_StockTransactions",
                column: "IngredientId1",
                principalTable: "Inventory_Ingredients",
                principalColumn: "Id");
        }
    }
}
