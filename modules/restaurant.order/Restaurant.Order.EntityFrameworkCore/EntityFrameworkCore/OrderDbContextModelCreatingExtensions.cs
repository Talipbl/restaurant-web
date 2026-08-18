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

                    sel.HasKey(x => x.Id);
                    sel.Property(x => x.Id).ValueGeneratedOnAdd();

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

                    sel.HasIndex("OrderLineId")
                        .HasDatabaseName("IX_OrderLineModifierSelections_OrderLineId");
                });
            });

            /* ========================================
             * OWNED COLLECTION: Payments
             * ======================================== */

            b.OwnsMany(x => x.Payments, payment =>
            {
                payment.ToTable(
                    OrderDbProperties.DbTablePrefix + "Payments",
                    OrderDbProperties.DbSchema
                );

                payment.WithOwner().HasForeignKey("OrderId");

                payment.HasKey(x => x.Id);
                payment.Property(x => x.Id).ValueGeneratedOnAdd();

                payment.Property(x => x.Type)
                    .HasConversion<int>()
                    .IsRequired();

                payment.Property(x => x.Amount)
                    .HasPrecision(18, 4)
                    .IsRequired();

                payment.Property(x => x.Tip)
                    .HasPrecision(18, 4)
                    .HasDefaultValue(0)
                    .IsRequired();

                payment.Property(x => x.PaidAt)
                    .IsRequired();

                payment.HasIndex("OrderId")
                    .HasDatabaseName("IX_Payments_OrderId");
            });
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

            // Şube + gün başına tek sayaç satırı - OrderManager'daki eşzamanlılık kontrolünün
            // (retry-on-conflict) dayandığı DB seviyesi garanti budur.
            b.HasIndex(x => new { x.OrganizationUnitId, x.SequenceDate })
                .IsUnique()
                .HasDatabaseName("IX_OrderSequences_OrganizationUnitId_SequenceDate");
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
