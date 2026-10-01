using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Restaurant.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class REST319_Branch_Cutover_Lock : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "CutoverBranchBoxId",
                table: "Shared_BranchOperationStates",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "CutoverLockedAt",
                table: "Shared_BranchOperationStates",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "CutoverLockedByUserId",
                table: "Shared_BranchOperationStates",
                type: "uniqueidentifier",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "CutoverBranchBoxId",
                table: "Shared_BranchOperationStates");

            migrationBuilder.DropColumn(
                name: "CutoverLockedAt",
                table: "Shared_BranchOperationStates");

            migrationBuilder.DropColumn(
                name: "CutoverLockedByUserId",
                table: "Shared_BranchOperationStates");
        }
    }
}
