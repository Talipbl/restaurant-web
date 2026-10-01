using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Restaurant.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class REST331_BranchBoxLanCertificate : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Devices_BranchBoxLanCertificates",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    OrganizationUnitId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    BranchBoxId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    HostName = table.Column<string>(type: "nvarchar(253)", maxLength: 253, nullable: false),
                    LanAddress = table.Column<string>(type: "nvarchar(45)", maxLength: 45, nullable: true),
                    PublishedLanAddress = table.Column<string>(type: "nvarchar(45)", maxLength: 45, nullable: true),
                    LanAddressPublishedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    RequestStatus = table.Column<int>(type: "int", nullable: true),
                    CsrPem = table.Column<string>(type: "nvarchar(max)", maxLength: 8192, nullable: true),
                    CsrPublicKeySha256 = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: true),
                    RequestedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    Attempts = table.Column<int>(type: "int", nullable: false),
                    NextAttemptAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ErrorCode = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: true),
                    CertificateChainPem = table.Column<string>(type: "nvarchar(max)", maxLength: 16384, nullable: true),
                    CertificatePublicKeySha256 = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: true),
                    Thumbprint = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: true),
                    NotBefore = table.Column<DateTime>(type: "datetime2", nullable: true),
                    NotAfter = table.Column<DateTime>(type: "datetime2", nullable: true),
                    IssuedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ReportedThumbprint = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: true),
                    ReportedNotAfter = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ReportedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ExtraProperties = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    ConcurrencyStamp = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Devices_BranchBoxLanCertificates", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Devices_BranchBoxLanCertificates_BoxId",
                table: "Devices_BranchBoxLanCertificates",
                column: "BranchBoxId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Devices_BranchBoxLanCertificates_NextAttemptAt",
                table: "Devices_BranchBoxLanCertificates",
                column: "NextAttemptAt");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Devices_BranchBoxLanCertificates");
        }
    }
}
