using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Restaurant.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class REST319_BranchBox_Activation_State : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "ActivatedAt",
                table: "Devices_BranchBoxes",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "BootstrapFailureCode",
                table: "Devices_BranchBoxes",
                type: "nvarchar(128)",
                maxLength: 128,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "BootstrapStateChangedAt",
                table: "Devices_BranchBoxes",
                type: "datetime2",
                nullable: true);

            // bkz. REST-319 - BACKFILL. Bu migration'dan önce Active olmuş kutular, enrollment
            // anında Active olmuştu (durum makinesi ayrılmadan önceki davranış); yazma
            // otoritesinin devredildiği an bu yüzden CredentialSetAt'tir. Boş bırakılsaydı
            // yönetim ekranı sahadaki her kutuyu "hiç aktive edilmemiş" gösterirdi.
            //
            // Status = 2 (Active) sayısal olarak yazılıyor: migration'lar enum'ın BUGÜNKÜ hâline
            // değil, o tarihteki şemaya bakmalıdır - enum'a sonradan eklenen değerler bu satırı
            // değiştirmemeli.
            migrationBuilder.Sql(@"
                UPDATE [Devices_BranchBoxes]
                SET [ActivatedAt] = [CredentialSetAt],
                    [BootstrapStateChangedAt] = [CredentialSetAt]
                WHERE [Status] = 2 AND [CredentialSetAt] IS NOT NULL;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ActivatedAt",
                table: "Devices_BranchBoxes");

            migrationBuilder.DropColumn(
                name: "BootstrapFailureCode",
                table: "Devices_BranchBoxes");

            migrationBuilder.DropColumn(
                name: "BootstrapStateChangedAt",
                table: "Devices_BranchBoxes");
        }
    }
}
