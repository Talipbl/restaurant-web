using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Restaurant.Persistence.Migrations
{
    /// <summary>
    /// OrderLineModifierSelection value object olur: identity <c>Id</c> kalkar, anahtar
    /// <c>(OrderLineId, Position)</c> olur.
    ///
    /// <para>
    /// <b>Elle yazıldı:</b> SQL Server identity'yi ALTER ile kaldıramaz ve yeniden adlandırılan Id,
    /// Position'a satır içi sıra yerine eski identity değerlerini taşırdı (<c>docs/pitfalls.md</c> →
    /// "EF Core, DbContext ve migration"). Sıra: yeni sütun → eski Id sırasıyla doldur → Id'yi düşür →
    /// yeni anahtar. Doğal anahtar (OrderLineId, ModifierOptionId) kopya seçimlerde kurulamazdı.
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
