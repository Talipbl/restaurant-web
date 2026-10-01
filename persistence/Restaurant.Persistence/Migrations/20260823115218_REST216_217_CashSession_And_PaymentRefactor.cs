using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Restaurant.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class REST216_217_CashSession_And_PaymentRefactor : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // bkz. REST-217 kabul kriteri - "mevcut ödeme satırları taşınır, yeni Guid'ler
            // üretilir, veri kaybı yok". EF'in otomatik ürettiği AlterColumn<Guid> (int -> Guid)
            // SQL Server'da int değerlerini uniqueidentifier'a DOĞRUDAN DÖNÜŞTÜREMEZ (geçersiz
            // dönüşüm, mevcut satır varsa migration hata verirdi) - bunun yerine: yeni bir Guid
            // sütunu DEFAULT NEWID() ile eklenir (bu, var olan HER satırı otomatik olarak taze bir
            // Guid ile doldurur), eski int Id + PK düşürülür, yeni sütun Id'ye yeniden adlandırılıp
            // PK yeniden kurulur. OrderId FK'sı (Payments->Orders) bu sütuna DOKUNMADIĞINDAN
            // etkilenmez.
            migrationBuilder.Sql(@"
ALTER TABLE [Order_Payments] ADD [Id_New] uniqueidentifier NOT NULL CONSTRAINT [DF_Order_Payments_Id_New] DEFAULT NEWID();
ALTER TABLE [Order_Payments] DROP CONSTRAINT [PK_Order_Payments];
ALTER TABLE [Order_Payments] DROP COLUMN [Id];
EXEC sp_rename N'[Order_Payments].[Id_New]', N'Id', 'COLUMN';
ALTER TABLE [Order_Payments] DROP CONSTRAINT [DF_Order_Payments_Id_New];
ALTER TABLE [Order_Payments] ADD CONSTRAINT [PK_Order_Payments] PRIMARY KEY CLUSTERED ([Id]);
");

            migrationBuilder.AddColumn<Guid>(
                name: "CashSessionId",
                table: "Order_Payments",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "ReceivedByUserId",
                table: "Order_Payments",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "TenantId",
                table: "Order_Payments",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "Shared_CashMovements",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    OrganizationUnitId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CashSessionId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Type = table.Column<int>(type: "int", nullable: false),
                    Amount = table.Column<decimal>(type: "decimal(18,4)", precision: 18, scale: 4, nullable: false),
                    Description = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    ExtraProperties = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    ConcurrencyStamp = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    CreationTime = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatorId = table.Column<Guid>(type: "uniqueidentifier", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Shared_CashMovements", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Shared_CashSessions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    OrganizationUnitId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CashierUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Status = table.Column<int>(type: "int", nullable: false),
                    OpeningFloat = table.Column<decimal>(type: "decimal(18,4)", precision: 18, scale: 4, nullable: false),
                    OpenedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    OpenedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ClosedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ClosedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    CountedCash = table.Column<decimal>(type: "decimal(18,4)", precision: 18, scale: 4, nullable: true),
                    ExpectedCash = table.Column<decimal>(type: "decimal(18,4)", precision: 18, scale: 4, nullable: true),
                    Difference = table.Column<decimal>(type: "decimal(18,4)", precision: 18, scale: 4, nullable: true),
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
                    table.PrimaryKey("PK_Shared_CashSessions", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Payments_CashSessionId",
                table: "Order_Payments",
                column: "CashSessionId");

            migrationBuilder.CreateIndex(
                name: "IX_Payments_PaidAt",
                table: "Order_Payments",
                column: "PaidAt");

            migrationBuilder.CreateIndex(
                name: "IX_CashMovements_CashSessionId",
                table: "Shared_CashMovements",
                column: "CashSessionId");

            migrationBuilder.CreateIndex(
                name: "IX_CashSessions_CashierUserId_Status",
                table: "Shared_CashSessions",
                columns: new[] { "CashierUserId", "Status" },
                unique: true,
                filter: "[Status] = 1");

            migrationBuilder.CreateIndex(
                name: "IX_CashSessions_OrganizationUnitId_Status",
                table: "Shared_CashSessions",
                columns: new[] { "OrganizationUnitId", "Status" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Shared_CashMovements");

            migrationBuilder.DropTable(
                name: "Shared_CashSessions");

            migrationBuilder.DropIndex(
                name: "IX_Payments_CashSessionId",
                table: "Order_Payments");

            migrationBuilder.DropIndex(
                name: "IX_Payments_PaidAt",
                table: "Order_Payments");

            migrationBuilder.DropColumn(
                name: "CashSessionId",
                table: "Order_Payments");

            migrationBuilder.DropColumn(
                name: "ReceivedByUserId",
                table: "Order_Payments");

            migrationBuilder.DropColumn(
                name: "TenantId",
                table: "Order_Payments");

            // bkz. Up() üstü açıklama - int identity değerleri Guid'e geçişte GERİ DÖNÜLEMEZ
            // kaybolduğundan (Up() tarafı zaten "veri kaybı yok" garantisini YALNIZCA ileri yönde
            // verir), Down() yalnızca yapısal şekli geri kurar - eski int Id DEĞERLERİ değil, yeni
            // bir identity sırası üretir.
            migrationBuilder.Sql(@"
ALTER TABLE [Order_Payments] ADD [Id_Old] int IDENTITY(1,1) NOT NULL;
ALTER TABLE [Order_Payments] DROP CONSTRAINT [PK_Order_Payments];
ALTER TABLE [Order_Payments] DROP COLUMN [Id];
EXEC sp_rename N'[Order_Payments].[Id_Old]', N'Id', 'COLUMN';
ALTER TABLE [Order_Payments] ADD CONSTRAINT [PK_Order_Payments] PRIMARY KEY CLUSTERED ([Id]);
");
        }
    }
}
