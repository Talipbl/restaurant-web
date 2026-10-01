using System;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Restaurant.Persistence.Data;

#nullable disable

namespace Restaurant.Persistence.Migrations
{
    /// <inheritdoc />
    [DbContext(typeof(WebDbContext))]
    [Migration("20260824090000_Add_OrderLine_PreparationStartedAt")]
    public partial class Add_OrderLine_PreparationStartedAt : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "PreparationStartedAt",
                table: "Order_OrderLines",
                type: "datetime2",
                nullable: true);
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "PreparationStartedAt",
                table: "Order_OrderLines");
        }
    }
}
