using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Restaurant.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Move_Product_Cost_To_ProductOrganizationUnit : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Cost",
                table: "Product_Products");

            migrationBuilder.AddColumn<decimal>(
                name: "Cost",
                table: "Product_ProductOrganizationUnits",
                type: "decimal(18,4)",
                precision: 18,
                scale: 4,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Currency",
                table: "Product_ProductOrganizationUnits",
                type: "nvarchar(3)",
                maxLength: 3,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "IsAvailableForSale",
                table: "Product_ProductOrganizationUnits",
                type: "bit",
                nullable: false,
                defaultValue: false);

            // Bu migration'dan ÖNCE var olan her ProductOrganizationUnit satırı, eski modelde
            // "satır varlığı = satışa açık" anlamına geliyordu (bkz. ProductManager). Yeni modelde
            // presence artık bunu garanti etmediğinden, mevcut kayıtları geriye dönük olarak
            // satışa açık işaretlemezsek her ürün her şubede aniden satıştan kalkmış olur.
            migrationBuilder.Sql("UPDATE Product_ProductOrganizationUnits SET IsAvailableForSale = 1");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Cost",
                table: "Product_ProductOrganizationUnits");

            migrationBuilder.DropColumn(
                name: "Currency",
                table: "Product_ProductOrganizationUnits");

            migrationBuilder.DropColumn(
                name: "IsAvailableForSale",
                table: "Product_ProductOrganizationUnits");

            migrationBuilder.AddColumn<decimal>(
                name: "Cost",
                table: "Product_Products",
                type: "decimal(18,4)",
                precision: 18,
                scale: 4,
                nullable: true);
        }
    }
}
