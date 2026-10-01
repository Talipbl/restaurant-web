using Microsoft.EntityFrameworkCore;
using Restaurant.Order.Domain;
using Restaurant.Order.Entities;
using Restaurant.Products.Constants;
using Restaurant.Shared.Enums;
using System;
using Volo.Abp;
using Volo.Abp.EntityFrameworkCore.Modeling;

namespace Restaurant.Order.EntityFrameworkCore;

public static class OrderDbContextModelCreatingExtensions
{
    public static void ConfigureOrder(
        this ModelBuilder builder)
    {
        Check.NotNull(builder, nameof(builder));

        builder.Entity<Entities.Order>(b =>
        {
            //Configure table & schema name
            b.ToTable(OrderDbProperties.DbTablePrefix + "Orders", OrderDbProperties.DbSchema);

            b.ConfigureByConvention();

            /* ========================================
             * SCALAR PROPERTIES
             * ======================================== */

            b.Property(x => x.OrderNumber)
                .IsRequired()
                .HasMaxLength(OrderConsts.MaxOrderNumberLength);

            // bkz. REST-294 - siparişi açan terminal. FK yok: terminal kavramı device modülünde
            // ve Order onu tanımaz.
            b.Property(x => x.TerminalId)
                .IsRequired(false);

            b.Property(x => x.OwnerOrganizationUnitId)
                .IsRequired(false);

            b.Property(x => x.OwnershipAcquiredAt)
                .IsRequired(false);

            b.Property(x => x.OwnershipVersion)
                .HasDefaultValue(0L)
                .IsConcurrencyToken()
                .IsRequired();

            b.Property(x => x.TotalAmount)
                .HasPrecision(18, 4)
                .HasDefaultValue(0);

            // bkz. REST-181
            b.Property(x => x.TotalTaxAmount)
                .HasPrecision(18, 4)
                .HasDefaultValue(0);

            b.Property(x => x.Status)
                .HasConversion<int>()
                .HasDefaultValue(OrderStatus.Open)
                .IsRequired();

            b.Property(x => x.ServiceType)
                .HasConversion<int>()
                .HasDefaultValue(ServiceType.Takeaway)
                .IsRequired();

            b.Property(x => x.TableId)
                .IsRequired(false);

            // bkz. REST-221
            b.Property(x => x.ClosedAt)
                .IsRequired(false);

            // bkz. REST-180
            b.Property(x => x.SalesChannel)
                .HasConversion<int>()
                .HasDefaultValue(SalesChannel.InStore)
                .IsRequired();

            /* ========================================
             * INDEXES
             * ======================================== */

            b.HasIndex(x => x.TenantId);

            b.HasIndex(x => new { x.TenantId, x.OrganizationUnitId });

            b.HasIndex(x => new { x.TenantId, x.OwnerOrganizationUnitId, x.Status })
                .HasDatabaseName("IX_Orders_TenantId_OwnerOrganizationUnitId_Status");

            // Durum bazlı filtreleme için (ör. "açık siparişler" listesi).
            b.HasIndex(x => x.Status)
                .HasDatabaseName("IX_Orders_Status");

            // Sipariş numarası, şube kapsamında benzersiz olmalı (bkz. OrderManager - şube+gün
            // bazlı sayaçtan üretiliyor). Soft-delete edilmiş kayıtlar filtreden hariç tutulur.
            b.HasIndex(x => new { x.OrganizationUnitId, x.OrderNumber })
                .IsUnique()
                .HasFilter("[IsDeleted] = 0")
                .HasDatabaseName("IX_Orders_OrganizationUnitId_OrderNumber");

            b.HasIndex(x => x.TableId)
                .HasDatabaseName("IX_Orders_TableId");

            /* ========================================
             * OWNED COLLECTION: Lines
             * ======================================== */

            b.OwnsMany(x => x.Lines, line =>
            {
                line.ToTable(
                    OrderDbProperties.DbTablePrefix + "OrderLines",
                    OrderDbProperties.DbSchema
                );

                line.WithOwner().HasForeignKey("OrderId");

                line.HasKey(x => x.Id);
                line.Property(x => x.Id).ValueGeneratedOnAdd();

                line.Property(x => x.ProductVariantId)
                    .IsRequired();

                line.Property(x => x.Quantity)
                    .HasPrecision(18, 4)
                    .IsRequired();

                line.Property(x => x.UnitPrice)
                    .HasPrecision(18, 4)
                    .IsRequired();

                line.Property(x => x.UnitCost)
                    .HasPrecision(18, 4)
                    .IsRequired(false);

                line.Property(x => x.DiscountAmount)
                    .HasPrecision(18, 4)
                    .HasDefaultValue(0)
                    .IsRequired();

                // bkz. REST-185 - bu satıra uygulanmış kampanyanın Id'si (manuel indirimde null).
                line.Property(x => x.CampaignId)
                    .IsRequired(false);

                line.Property(x => x.LineTotal)
                    .HasPrecision(18, 4)
                    .IsRequired();

                // bkz. REST-181
                line.Property(x => x.TaxRate)
                    .HasPrecision(5, 2)
                    .IsRequired();

                line.Property(x => x.TaxAmount)
                    .HasPrecision(18, 4)
                    .HasDefaultValue(0)
                    .IsRequired();

                line.Property(x => x.Status)
                    .HasConversion<int>()
                    .HasDefaultValue(OrderLineStatus.New)
                    .IsRequired();

                line.Property(x => x.FiredAt)
                    .IsRequired(false);

                line.Property(x => x.PreparationStartedAt)
                    .IsRequired(false);

                // bkz. REST-229
                line.Property(x => x.ReadyAt)
                    .IsRequired(false);

                line.Property(x => x.DeliveredAt)
                    .IsRequired(false);

                line.Property(x => x.WasteReason)
                    .HasConversion<int?>()
                    .IsRequired(false);

                line.Property(x => x.WasteReasonNote)
                    .HasMaxLength(OrderLineConsts.MaxWasteReasonNoteLength)
                    .IsRequired(false);

                // bkz. REST-183
                line.Property(x => x.ModifierChargeAmount)
                    .HasPrecision(18, 4)
                    .HasDefaultValue(0)
                    .IsRequired();

                line.HasIndex("OrderId")
                    .HasDatabaseName("IX_OrderLines_OrderId");

                line.HasIndex(x => x.ProductVariantId)
                    .HasDatabaseName("IX_OrderLines_ProductVariantId");

                line.HasIndex(x => x.Status)
                    .HasDatabaseName("IX_OrderLines_Status");

                /* ========================================
                 * OWNED COLLECTION (Lines İÇİNDE nested): SelectedModifiers (bkz. REST-183)
                 * ======================================== */

                line.OwnsMany(x => x.SelectedModifiers, sel =>
                {
                    sel.ToTable(
                        OrderDbProperties.DbTablePrefix + "OrderLineModifierSelections",
                        OrderDbProperties.DbSchema
                    );

                    sel.WithOwner().HasForeignKey("OrderLineId");

                    // bkz. REST-319 - value object: veritabanının ürettiği identity YOK. Anahtar
                    // satır + satırdaki sıra; sırayı OrderLine atar. İkinci bir identity tablosu,
                    // kutuya geçmişi aktarırken satır kimliklerini korumayı imkânsız kılıyordu
                    // (SQL Server bir oturumda yalnız BİR tabloda IDENTITY_INSERT açık tutar).
                    sel.Property(x => x.Position).ValueGeneratedNever();
                    sel.HasKey("OrderLineId", nameof(OrderLineModifierSelection.Position));

                    sel.Property(x => x.ModifierGroupId)
                        .IsRequired();

                    sel.Property(x => x.ModifierOptionId)
                        .IsRequired();

                    sel.Property(x => x.Name)
                        .IsRequired()
                        .HasMaxLength(ModifierOptionConsts.MaxNameLength);

                    sel.Property(x => x.ExtraCharge)
                        .HasPrecision(18, 4)
                        .IsRequired();

                    // OrderLineId için ayrı indeks yok: birincil anahtarın ilk sütunu onu karşılıyor.
                });
            });

            /* ========================================
             * Payments: normal one-to-many (REST-217 - artık [Owned] DEĞİL, bkz. Payment sınıf
             * üstü açıklaması). IOrderDbContext'te BİLİNÇLİ olarak DbSet<Payment> YOK; yalnızca
             * OrderEntityFrameworkCoreModule'de manuel IReadOnlyRepository<Payment, Guid> olarak
             * kaydedilir.
             * ======================================== */

            b.HasMany(x => x.Payments)
                .WithOne()
                .HasForeignKey(x => x.OrderId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<OrderOwnershipTransfer>(b =>
        {
            b.ToTable(OrderDbProperties.DbTablePrefix + "OrderOwnershipTransfers", OrderDbProperties.DbSchema);

            b.ConfigureByConvention();

            b.Property(x => x.Reason)
                .IsRequired()
                .HasMaxLength(OrderConsts.MaxOwnershipTransferReasonLength);

            b.Property(x => x.CorrelationId)
                .IsRequired(false)
                .HasMaxLength(64);

            b.Property(x => x.Kind)
                .HasConversion<int>()
                .IsRequired();

            b.HasIndex(x => x.TenantId);
            b.HasIndex(x => new { x.TenantId, x.OrganizationUnitId, x.OrderId })
                .HasDatabaseName("IX_OrderOwnershipTransfers_TenantId_OrganizationUnitId_OrderId");

            b.HasOne<Entities.Order>()
                .WithMany()
                .HasForeignKey(x => x.OrderId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<Payment>(b =>
        {
            b.ToTable(OrderDbProperties.DbTablePrefix + "Payments", OrderDbProperties.DbSchema);

            b.ConfigureByConvention();

            b.Property(x => x.OrderId)
                .IsRequired();

            b.Property(x => x.Type)
                .HasConversion<int>()
                .IsRequired();

            b.Property(x => x.Amount)
                .HasPrecision(18, 4)
                .IsRequired();

            b.Property(x => x.Tip)
                .HasPrecision(18, 4)
                .HasDefaultValue(0)
                .IsRequired();

            b.Property(x => x.PaidAt)
                .IsRequired();

            b.Property(x => x.ReceivedByUserId)
                .IsRequired(false);

            b.Property(x => x.CashSessionId)
                .IsRequired(false);

            b.HasIndex(x => x.OrderId)
                .HasDatabaseName("IX_Payments_OrderId");

            // bkz. REST-216/217 - kasa oturumu raporlarının gruplandırdığı alanlar.
            b.HasIndex(x => x.CashSessionId)
                .HasDatabaseName("IX_Payments_CashSessionId");

            b.HasIndex(x => x.PaidAt)
                .HasDatabaseName("IX_Payments_PaidAt");
        });

        builder.Entity<OrderSequence>(b =>
        {
            //Configure table & schema name
            b.ToTable(OrderDbProperties.DbTablePrefix + "OrderSequences", OrderDbProperties.DbSchema);

            b.ConfigureByConvention();

            /* ========================================
             * SCALAR PROPERTIES
             * ======================================== */

            b.Property(x => x.OrganizationUnitId)
                .IsRequired();

            b.Property(x => x.SequenceDate)
                .HasColumnType("date")
                .IsRequired();

            b.Property(x => x.LastNumber)
                .IsRequired();

            /* ========================================
             * INDEXES
             * ======================================== */

            // bkz. REST-294 - şube + TERMİNAL + gün başına tek sayaç satırı. Terminal boyutu
            // eklenmeseydi kutudaki iki terminal aynı sayaç satırı için yarışırdı; ayrı satır,
            // yarışı ortadan kaldırır.
            //
            // HasFilter(null) ŞART: EF, nullable bir kolon unique index'e girdiğinde varsayılan
            // olarak "[TerminalId] IS NOT NULL" filtresi üretir. O filtreyle BULUT satırları
            // (TerminalId = null) benzersizlik korumasının DIŞINDA kalır ve aynı şube/gün için
            // birden çok sayaç satırı oluşabilirdi — yani REST-308 bulut tarafında açık kalırdı.
            // SQL Server unique index'te NULL'ları birbirine eşit sayar; filtre kaldırılınca
            // (şube, null, gün) için de tek satır garantisi doğar.
            b.HasIndex(x => new { x.OrganizationUnitId, x.TerminalId, x.SequenceDate })
                .IsUnique()
                .HasFilter(null)
                .HasDatabaseName("IX_OrderSequences_OrganizationUnitId_TerminalId_SequenceDate");
        });

        builder.Entity<Table>(b =>
        {
            //Configure table & schema name
            b.ToTable(OrderDbProperties.DbTablePrefix + "Tables", OrderDbProperties.DbSchema);

            b.ConfigureByConvention();

            /* ========================================
             * SCALAR PROPERTIES
             * ======================================== */

            b.Property(x => x.Number)
                .IsRequired()
                .HasMaxLength(TableConsts.MaxNumberLength);

            // bkz. REST-226
            b.Property(x => x.Zone)
                .IsRequired(false)
                .HasMaxLength(TableConsts.MaxZoneLength);

            b.Property(x => x.IsOccupied)
                .HasDefaultValue(false)
                .IsRequired();

            /* ========================================
             * INDEXES
             * ======================================== */

            b.HasIndex(x => x.TenantId);

            b.HasIndex(x => new { x.TenantId, x.OrganizationUnitId });

            // Masa numarası, şube kapsamında benzersiz olmalı (bkz. OrderErrorCodes.DuplicateTableNumber).
            b.HasIndex(x => new { x.OrganizationUnitId, x.Number })
                .IsUnique()
                .HasFilter("[IsDeleted] = 0")
                .HasDatabaseName("IX_Tables_OrganizationUnitId_Number");
        });
    }
}
