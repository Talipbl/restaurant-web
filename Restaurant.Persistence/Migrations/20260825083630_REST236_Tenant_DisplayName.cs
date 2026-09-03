using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Restaurant.Web.Migrations
{
    /// <inheritdoc />
    public partial class REST236_Tenant_DisplayName : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "DisplayName",
                table: "AbpTenants",
                type: "nvarchar(64)",
                maxLength: 64,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "DisplayName",
                table: "AbpTenants");
        }
    }
}
