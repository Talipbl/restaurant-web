using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Restaurant.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class REST271_TenantProfile : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Shared_TenantProfiles",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    ContactFullName = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: true),
                    ContactTitle = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: true),
                    ContactEmail = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: true),
                    ContactPhone = table.Column<string>(type: "nvarchar(16)", maxLength: 16, nullable: true),
                    ContactEmailVerifiedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    LegalName = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: true),
                    LegalEntityType = table.Column<int>(type: "int", nullable: true),
                    TaxOffice = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: true),
                    TaxNumber = table.Column<string>(type: "nvarchar(11)", maxLength: 11, nullable: true),
                    MersisNo = table.Column<string>(type: "nvarchar(16)", maxLength: 16, nullable: true),
                    BusinessAddress_Country = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    BusinessAddress_City = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    BusinessAddress_District = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    BusinessAddress_Line = table.Column<string>(type: "nvarchar(512)", maxLength: 512, nullable: false),
                    BusinessAddress_PostalCode = table.Column<string>(type: "nvarchar(16)", maxLength: 16, nullable: false),
                    BillingAddress_Country = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    BillingAddress_City = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    BillingAddress_District = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    BillingAddress_Line = table.Column<string>(type: "nvarchar(512)", maxLength: 512, nullable: false),
                    BillingAddress_PostalCode = table.Column<string>(type: "nvarchar(16)", maxLength: 16, nullable: false),
                    BusinessType = table.Column<int>(type: "int", nullable: true),
                    ServiceTypes = table.Column<int>(type: "int", nullable: false),
                    SeatCapacity = table.Column<int>(type: "int", nullable: true),
                    BranchCount = table.Column<int>(type: "int", nullable: true),
                    EmployeeRange = table.Column<int>(type: "int", nullable: true),
                    BillingEmail = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: true),
                    IsEInvoiceTaxpayer = table.Column<bool>(type: "bit", nullable: false),
                    Website = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: true),
                    InstagramHandle = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: true),
                    TermsVersion = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: true),
                    TermsAcceptedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    TermsAcceptedIp = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: true),
                    TermsAcceptedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    MarketingConsent = table.Column<bool>(type: "bit", nullable: false),
                    ExtraProperties = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    ConcurrencyStamp = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    CreationTime = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatorId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    LastModificationTime = table.Column<DateTime>(type: "datetime2", nullable: true),
                    LastModifierId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    IsDeleted = table.Column<bool>(type: "bit", nullable: false, defaultValue: false),
                    DeleterId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    DeletionTime = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Shared_TenantProfiles", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_TenantProfiles_TenantId",
                table: "Shared_TenantProfiles",
                column: "TenantId",
                unique: true,
                filter: "[TenantId] IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Shared_TenantProfiles");
        }
    }
}
