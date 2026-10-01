using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Restaurant.Persistence.Migrations
{
    /// <summary>
    /// bkz. REST-319 - OrderLineModifierSelection value object oldu: veritabanının ürettiği
    /// identity <c>Id</c> kalkıyor, anahtar <c>(OrderLineId, Position)</c> oluyor.
    ///
    /// <para>
    /// <b>Elle yazıldı.</b> EF'in ürettiği "Id'yi Position olarak yeniden adlandır, identity'yi
    /// AlterColumn ile kaldır" iki sebeple kullanılamaz: SQL Server bir sütunun identity özelliğini
    /// ALTER ile kaldıramaz (sütun düşürülüp yeniden kurulmalı) ve çalışsaydı Position eski identity
    /// değerlerini (1573, 1574, ...) taşırdı - satır içindeki sıra olmazdı. Sıra: yeni sütun → eski
    /// Id sırasıyla doldur → Id'yi düşür → yeni anahtar. Aynı seçenek bir satırda iki kez
    /// seçilebildiği için doğal anahtar (OrderLineId, ModifierOptionId) KULLANILMADI: geçmiş
    /// veride kopya varsa birincil anahtar kurulamazdı.
    /// </para>
    /// </summary>
    public partial class REST319_ModifierSelection_ValueObject : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropPrimaryKey(
                name: "PK_Order_OrderLineModifierSelections",
                table: "Order_OrderLineModifierSelections");

            // Birincil anahtarın ilk sütunu (OrderLineId) bu indeksi karşılıyor.
            migrationBuilder.DropIndex(
                name: "IX_OrderLineModifierSelections_OrderLineId",
                table: "Order_OrderLineModifierSelections");

            migrationBuilder.AddColumn<int>(
                name: "Position",
                table: "Order_OrderLineModifierSelections",
                type: "int",
                nullable: false,
                defaultValue: 0);

            // Mevcut seçimlerin satır içindeki sırası eski identity sırasından türetiliyor (0'dan).
            //
            // EXEC içinde, bilerek: EF bu migration'ın betiğinde bütün komutları TEK batch'e koyuyor
            // (GO yalnız en sonda). SQL Server batch'i çalıştırmadan önce derlediği için, betik
            // sqlcmd/SSMS ile tek parça çalıştırılırsa hemen üstte eklenen [Position] sütunu derleme
            // anında yoktur ve "Invalid column name" ile patlar. Dinamik SQL çalışma anında derlenir.
            migrationBuilder.Sql(@"
EXEC(N'
WITH Ordered AS (
    SELECT [Position],
           ROW_NUMBER() OVER (PARTITION BY [OrderLineId] ORDER BY [Id]) - 1 AS [NewPosition]
    FROM [Order_OrderLineModifierSelections]
)
UPDATE Ordered SET [Position] = [NewPosition];');");

            migrationBuilder.DropColumn(
                name: "Id",
                table: "Order_OrderLineModifierSelections");

            migrationBuilder.AddPrimaryKey(
                name: "PK_Order_OrderLineModifierSelections",
                table: "Order_OrderLineModifierSelections",
                columns: new[] { "OrderLineId", "Position" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropPrimaryKey(
                name: "PK_Order_OrderLineModifierSelections",
                table: "Order_OrderLineModifierSelections");

            // Identity sütunu mevcut tabloya eklenince SQL Server satırları kendisi numaralar.
            migrationBuilder.AddColumn<int>(
                name: "Id",
                table: "Order_OrderLineModifierSelections",
                type: "int",
                nullable: false)
                .Annotation("SqlServer:Identity", "1, 1");

            migrationBuilder.DropColumn(
                name: "Position",
                table: "Order_OrderLineModifierSelections");

            migrationBuilder.AddPrimaryKey(
                name: "PK_Order_OrderLineModifierSelections",
                table: "Order_OrderLineModifierSelections",
                column: "Id");

            migrationBuilder.CreateIndex(
                name: "IX_OrderLineModifierSelections_OrderLineId",
                table: "Order_OrderLineModifierSelections",
                column: "OrderLineId");
        }
    }
}
