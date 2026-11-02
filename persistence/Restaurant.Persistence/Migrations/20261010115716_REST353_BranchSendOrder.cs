using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Restaurant.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class REST353_BranchSendOrder : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<long>(
                name: "BranchSeq",
                table: "Sync_EventOutboxes",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.CreateIndex(
                name: "IX_Sync_EventOutboxes_TenantId_OrganizationUnitId_Status_BranchSeq",
                table: "Sync_EventOutboxes",
                columns: new[] { "TenantId", "OrganizationUnitId", "Status", "BranchSeq" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Sync_EventOutboxes_TenantId_OrganizationUnitId_Status_BranchSeq",
                table: "Sync_EventOutboxes");

            migrationBuilder.DropColumn(
                name: "BranchSeq",
                table: "Sync_EventOutboxes");
        }
    }
}
