using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Restaurant.Persistence.Data;

#nullable disable

namespace Restaurant.Persistence.Migrations
{
    /// <inheritdoc />
    [DbContext(typeof(WebDbContext))]
    [Migration("20260720120000_Added_Subrecipes_To_Recipe")]
    public partial class Added_Subrecipes_To_Recipe : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Subrecipes",
                table: "Recipe_Recipes",
                type: "nvarchar(max)",
                nullable: false,
                defaultValue: "");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Subrecipes",
                table: "Recipe_Recipes");
        }
    }
}
