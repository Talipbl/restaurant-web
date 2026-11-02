using Microsoft.EntityFrameworkCore;
using Restaurant.Inventory.Entities;
using Restaurant.Shared.EntityFrameworkCore;
using System;
using Volo.Abp;
using Volo.Abp.EntityFrameworkCore.Modeling;

namespace Restaurant.Inventory.EntityFrameworkCore;

public static class InventoryDbContextModelCreatingExtensions
{
    public static void ConfigureInventory(
        this ModelBuilder builder)
    {
        Check.NotNull(builder, nameof(builder));

        builder.Entity<IngredientDefinition>(b =>
        {
            //Configure table & schema name
            b.ToTable(InventoryDbProperties.DbTablePrefix + "IngredientDefinitions", InventoryDbProperties.DbSchema);

            b.ConfigureByConvention();

            /* ========================================
             * SCALAR PROPERTIES
             * ======================================== */

            b.Property(x => x.Name)
                .IsRequired()
                .HasMaxLength(IngredientConsts.MaxNameLength);

            b.Property(x => x.Code)
                .IsRequired()
                .HasMaxLength(IngredientConsts.MaxCodeLength);

            b.Property(x => x.Description)
                .HasMaxLength(IngredientConsts.MaxDescriptionLength);

            // AllergenTags bitmask, nutrisyon "per base unit" (UnitCost ile aynı hassasiyet).
            b.Property(x => x.AllergenTags)
                .HasDefaultValue(AllergenType.None);

            b.Property(x => x.CaloriesPerBaseUnit).HasPrecision(18, 4);
            b.Property(x => x.ProteinPerBaseUnit).HasPrecision(18, 4);
            b.Property(x => x.FatPerBaseUnit).HasPrecision(18, 4);
            b.Property(x => x.CarbsPerBaseUnit).HasPrecision(18, 4);

            /* ========================================
             * INDEXES
             * ======================================== */
            b.HasIndex(x => x.TenantId);

            // Code tenant sınırları içinde benzersizdir. Soft-delete edilmiş kayıtlar hariç tutulur;
            // böylece silinmiş bir kayıt kodu kalıcı olarak kilitlenmez.
            b.HasIndex(x => new { x.TenantId, x.Code })
                .IsUnique()
                .HasFilter("[IsDeleted] = 0")
                .HasDatabaseName("IX_IngredientDefinitions_TenantId_Code");

            // Name üzerinde arama için index
            b.HasIndex(x => x.Name)
                .HasDatabaseName("IX_IngredientDefinitions_Name");

            /* ========================================
             * VALUE OBJECT: BaseUnit (Owned Type)
             * ======================================== */

            b.OwnsOne(x => x.BaseUnit, unit =>
            {
                unit.Property(u => u.Code)
                    .HasColumnName("BaseUnitCode")
                    .HasMaxLength(10)
                    .IsRequired();

                unit.Property(u => u.Name)
                    .HasColumnName("BaseUnitName")
                    .HasMaxLength(50)
                    .IsRequired();

                unit.Property(u => u.Type)
                    .HasColumnName("BaseUnitType")
                    .IsRequired();
            });

            /* ========================================
             * OWNED COLLECTION: UnitConversions
             * ======================================== */

            b.OwnsMany(x => x.UnitConversions, conversion =>
            {
                conversion.ToTable(
                    InventoryDbProperties.DbTablePrefix + "IngredientUnitConversions",
                    InventoryDbProperties.DbSchema
                );

                conversion.WithOwner().HasForeignKey("IngredientDefinitionId");

                conversion.HasKey(x => x.Id);
                conversion.Property(x => x.Id).ValueGeneratedOnAdd();

                conversion.Property(c => c.ConversionFactor)
                    .HasPrecision(18, 6)
                    .IsRequired();

                conversion.Property(c => c.IsForPurchase).HasDefaultValue(true);
                conversion.Property(c => c.IsForRecipe).HasDefaultValue(true);

                conversion.OwnsOne(c => c.AlternativeUnit, unit =>
                {
                    unit.Property(u => u.Code)
                        .HasColumnName("UnitCode")
                        .HasMaxLength(10)
                        .IsRequired();

                    unit.Property(u => u.Name)
                        .HasColumnName("UnitName")
                        .HasMaxLength(50)
                        .IsRequired();

                    unit.Property(u => u.Type)
                        .HasColumnName("UnitType")
                        .IsRequired();
                });

                conversion.HasIndex("IngredientDefinitionId")
                    .HasDatabaseName("IX_IngredientUnitConversions_IngredientDefinitionId");
            });

            // Soft delete filtresi (ABP otomatik ekler)
            //b.HasQueryFilter(x => !x.IsDeleted);
        });

        builder.Entity<Ingredient>(b =>
        {
            //Configure table & schema name
            b.ToTable(InventoryDbProperties.DbTablePrefix + "Ingredients", InventoryDbProperties.DbSchema);

            b.ConfigureByConvention();

            /* ========================================
             * SCALAR PROPERTIES
             * ======================================== */

            b.Property(x => x.IngredientDefinitionId)
                .IsRequired();

            b.Property(x => x.CurrentStock)
                .HasPrecision(18, 4)
                .HasDefaultValue(0);

            b.Property(x => x.ReorderPoint)
                .HasPrecision(18, 4)
                .HasDefaultValue(0);

            b.Property(x => x.TargetStockLevel)
                .HasPrecision(18, 4)
                .IsRequired(false);

            b.Property(x => x.UnitCost)
                .HasPrecision(18, 4);

            b.Property(x => x.Currency)
                .IsRequired()
                .HasMaxLength(3)
                .HasDefaultValue("TRY");

            b.Property(x => x.PreferredSupplierId)
                .IsRequired(false);

            b.Property(x => x.LeadTimeDays)
                .IsRequired(false);

            b.Property(x => x.IsActive)
                .HasDefaultValue(true);

            /* ========================================
             * RELATIONSHIPS
             * ======================================== */

            b.HasOne<IngredientDefinition>()
                .WithMany()
                .HasForeignKey(x => x.IngredientDefinitionId)
                .OnDelete(DeleteBehavior.Restrict);

            /* ========================================
             * INDEXES
             * ======================================== */
            b.HasIndex(x => new { x.TenantId, x.OrganizationUnitId });

            // Aynı tanımın aynı şubede yalnızca bir stok kaydı olabilir
            b.HasIndex(x => new { x.IngredientDefinitionId, x.OrganizationUnitId })
                .IsUnique()
                .HasFilter("[IsDeleted] = 0")
                .HasDatabaseName("IX_Ingredients_IngredientDefinitionId_OrganizationUnitId");

            // IsActive filtresi için index
            b.HasIndex(x => x.IsActive)
                .HasDatabaseName("IX_Ingredients_IsActive");

            // Soft delete filtresi (ABP otomatik ekler)
            //b.HasQueryFilter(x => !x.IsDeleted);
        });

        builder.Entity<StockTransaction>(b =>
        {
            //Configure table & schema name
            b.ToTable(InventoryDbProperties.DbTablePrefix + "StockTransactions", InventoryDbProperties.DbSchema);

            b.ConfigureByConvention();

            // Primary Key
            b.HasKey(x => x.Id);

            /* ========================================
             * SCALAR PROPERTIES
             * ======================================== */

            b.Property(x => x.IngredientId)
                .IsRequired();

            b.Property(x => x.Quantity)
                .HasPrecision(18, 4)
                .IsRequired();

            b.Property(x => x.Type)
                .IsRequired();

            b.Property(x => x.ReferenceNumber)
                .HasMaxLength(StockTransactionConsts.MaxReferenceNumberLength)
                .IsRequired(false);

            b.Property(x => x.Notes)
                .HasMaxLength(StockTransactionConsts.MaxNotesLength)
                .IsRequired(false);

            b.Property(x => x.UnitCost)
                .HasPrecision(18, 4)
                .IsRequired();

            b.Property(x => x.OrderLineId)
                .IsRequired(false);

            b.Property(x => x.OrderLineKey)
                .IsRequired(false);

            b.Property(x => x.BatchId)
                .IsRequired(false);

            b.Property(x => x.BatchNumber)
                .HasMaxLength(StockBatchConsts.MaxBatchNumberLength)
                .IsRequired(false);

            b.Property(x => x.ExpirationDate)
                .IsRequired(false);

            b.Property(x => x.IngredientUnitCostAfter)
                .HasPrecision(18, 4)
                .IsRequired(false);

            /* ========================================
             * RELATIONSHIPS
             * ======================================== */

            // StockTransaction -> Ingredient (many-to-one)
            //
            // Ters navigasyon AÇIKÇA veriliyor. Parametresiz WithMany() "ters
            // navigasyon yok" demek; Ingredient.StockTransactions koleksiyonu o zaman İKİNCİ bir
            // ilişki olarak keşfediliyor ve EF modele gölge bir IngredientId1 yabancı anahtarı
            // ekliyordu. Kolonu hiçbir migration üretmediği için model ile şema ayrışıyor:
            // migration'larla kurulan TEMİZ bir veritabanında her StockTransaction sorgusu
            // "Invalid column name 'IngredientId1'" ile düşüyor. Mevcut veritabanlarında kolon
            // elle oluştuğu için hata yıllardır görünmedi.
            b.HasOne(x => x.Ingredient)
                .WithMany(x => x.StockTransactions)
                .HasForeignKey(x => x.IngredientId)
                .OnDelete(DeleteBehavior.Restrict); // Ingredient silinirse transaction silinmesin

            // StockTransaction -> StockBatch (many-to-one) - batch silinmez ama
            // yine de Restrict, StockTransaction gibi geçmişe dönük kayıtlar hiçbir zaman cascade
            // ile silinmemeli.
            b.HasOne<StockBatch>()
                .WithMany()
                .HasForeignKey(x => x.BatchId)
                .OnDelete(DeleteBehavior.Restrict);

            /* ========================================
             * INDEXES
             * ======================================== */

            // IngredientId ile sorgu için
            b.HasIndex(x => x.IngredientId)
                .HasDatabaseName("IX_StockTransactions_IngredientId");

            // Bir sipariş satırına ait tüm hareketleri bulmak için (Comp/Waste ters kayıt handler'ları)
            b.HasIndex(x => x.OrderLineId)
                .HasDatabaseName("IX_StockTransactions_OrderLineId");

            // Bulut, kutudan gelen satırın hareketlerini satır anahtarıyla bulur.
            b.HasIndex(x => x.OrderLineKey)
                .HasDatabaseName("IX_StockTransactions_OrderLineKey");

            // Bir partiye ait tüm hareketleri bulmak için
            b.HasIndex(x => x.BatchId)
                .HasDatabaseName("IX_StockTransactions_BatchId");

            // Tarih bazlı raporlar için
            b.HasIndex(x => x.CreationTime)
                .HasDatabaseName("IX_StockTransactions_CreationTime");

            // ReferenceNumber ile arama için
            b.HasIndex(x => x.ReferenceNumber)
                .HasDatabaseName("IX_StockTransactions_ReferenceNumber");

            // Type bazlı filtreleme için
            b.HasIndex(x => x.Type)
                .HasDatabaseName("IX_StockTransactions_Type");

            // Composite index: Ingredient + Date (raporlama için)
            b.HasIndex(x => new { x.IngredientId, x.CreationTime })
                .HasDatabaseName("IX_StockTransactions_IngredientId_CreationTime");
        });

        builder.Entity<Supplier>(b =>
        {
            //Configure table & schema name
            b.ToTable(
                InventoryDbProperties.DbTablePrefix + "Suppliers",
                InventoryDbProperties.DbSchema
            );

            b.ConfigureByConvention();

            /* ========================================
             * SCALAR PROPERTIES
             * ======================================== */

            b.Property(x => x.Title)
                .IsRequired()
                .HasMaxLength(SupplierConsts.MaxTitleLength);

            b.Property(x => x.IdentityNumber)
                .IsRequired()
                .HasMaxLength(SupplierConsts.IdentityNumberLength);

            b.Property(x => x.Code)
                .IsRequired()
                .HasMaxLength(SupplierConsts.MaxCodeLength);

            b.Property(x => x.Description)
                .HasMaxLength(SupplierConsts.MaxDescriptionLength);

            b.Property(x => x.TaxOffice)
                .HasMaxLength(SupplierConsts.MaxTaxOfficeLength);

            b.Property(x => x.ContactPerson)
                .HasMaxLength(SupplierConsts.MaxContactPersonLength);

            b.Property(x => x.PhoneNumber)
                .HasMaxLength(SupplierConsts.MaxPhoneNumberLength);

            b.Property(x => x.Email)
                .HasMaxLength(SupplierConsts.MaxEmailLength);

            b.Property(x => x.Address)
                .HasMaxLength(SupplierConsts.MaxAddressLength);

            b.Property(x => x.IsActive)
                .HasDefaultValue(true);

            /* ========================================
             * INDEXES
             * ======================================== */

            // ABP multi-tenant query performansı için sık kullanılan index
            b.HasIndex(x => x.TenantId);

            // Code tenant sınırları içinde benzersizdir; soft-delete edilmiş kayıtlar hariçtir.
            b.HasIndex(x => new { x.TenantId, x.Code })
                .IsUnique()
                .HasFilter("[IsDeleted] = 0")
                .HasDatabaseName("IX_Suppliers_TenantId_Code");

            // Title üzerinde arama için
            b.HasIndex(x => x.Title)
                .HasDatabaseName("IX_Suppliers_Title");

            // Aktiflik filtresi için
            b.HasIndex(x => x.IsActive)
                .HasDatabaseName("IX_Suppliers_IsActive");

            // VKN/TCKN araması için (opsiyonel ama genelde iş görür)
            b.HasIndex(x => x.IdentityNumber)
                .HasDatabaseName("IX_Suppliers_IdentityNumber");

            /* ========================================
             * RELATIONSHIPS
             * ======================================== */

            b.HasMany(x => x.Ingredients)
                .WithOne(i => i.PreferredSupplier)
               .HasForeignKey(i => i.PreferredSupplierId)
               .OnDelete(DeleteBehavior.NoAction);

            // Soft delete filtresi (ABP otomatik ekler)
            // b.HasQueryFilter(x => !x.IsDeleted);
        });

        builder.Entity<SupplierIngredient>(b =>
        {
            //Configure table & schema name
            b.ToTable(
                InventoryDbProperties.DbTablePrefix + "SupplierIngredients",
                InventoryDbProperties.DbSchema
            );

            b.ConfigureByConvention();

            /* ========================================
             * SCALAR PROPERTIES
             * ======================================== */

            b.Property(x => x.SupplierId)
                .IsRequired();

            b.Property(x => x.IngredientDefinitionId)
                .IsRequired();

            b.Property(x => x.UnitPrice)
                .HasPrecision(18, 4)
                .IsRequired();

            b.Property(x => x.TaxRate)
                .HasPrecision(5, 2)
                .IsRequired();

            b.Property(x => x.Currency)
                .IsRequired()
                .HasMaxLength(SupplierIngredientConsts.MaxCurrencyLength);

            b.Property(x => x.PurchaseUnitCode)
                .IsRequired()
                .HasMaxLength(SupplierIngredientConsts.MaxPurchaseUnitCodeLength);

            b.Property(x => x.ValidFrom)
                .IsRequired();

            b.Property(x => x.ValidTo)
                .IsRequired(false);

            b.Property(x => x.MinimumOrderQuantity)
                .HasPrecision(18, 4)
                .IsRequired(false);

            b.Property(x => x.LeadTimeDays)
                .IsRequired(false);

            b.Property(x => x.IsActive)
                .HasDefaultValue(true);

            /* ========================================
             * RELATIONSHIPS
             * ======================================== */

            // Tedarikçi veya malzeme tanımı silinemez - geçmiş fiyat kayıtları raporlama/mutabakat
            // için korunmalı (bkz. IngredientDefinition ile aynı gerekçe, Ingredient.HasOne<IngredientDefinition>()).
            b.HasOne<Supplier>()
                .WithMany()
                .HasForeignKey(x => x.SupplierId)
                .OnDelete(DeleteBehavior.Restrict);

            b.HasOne<IngredientDefinition>()
                .WithMany()
                .HasForeignKey(x => x.IngredientDefinitionId)
                .OnDelete(DeleteBehavior.Restrict);

            /* ========================================
             * INDEXES
             * ======================================== */

            b.HasIndex(x => x.TenantId);

            // Geçerlilik çakışması sorgusu ve "güncel fiyat" seçimi bu index üzerinden çalışır.
            // Çakışma yasağı tek bir SQL index ile ifade edilemediğinden domain kuralı olarak
            // AppService'te doğrulanır (bkz. SupplierIngredientAppService).
            b.HasIndex(x => new { x.SupplierId, x.IngredientDefinitionId, x.ValidFrom })
                .HasDatabaseName("IX_SupplierIngredients_SupplierId_IngredientDefinitionId_ValidFrom");

            b.HasIndex(x => x.IngredientDefinitionId)
                .HasDatabaseName("IX_SupplierIngredients_IngredientDefinitionId");

            // Soft delete filtresi (ABP otomatik ekler)
            //b.HasQueryFilter(x => !x.IsDeleted);
        });

        builder.Entity<PurchaseOrder>(b =>
        {
            //Configure table & schema name
            b.ToTable(InventoryDbProperties.DbTablePrefix + "PurchaseOrders", InventoryDbProperties.DbSchema);

            b.ConfigureByConvention();

            /* ========================================
             * SCALAR PROPERTIES
             * ======================================== */

            b.Property(x => x.SupplierId)
                .IsRequired();

            b.Property(x => x.OrderNumber)
                .IsRequired()
                .HasMaxLength(PurchaseOrderConsts.MaxOrderNumberLength);

            b.Property(x => x.OrderDate)
                .IsRequired();

            b.Property(x => x.ExpectedDeliveryDate)
                .IsRequired(false);

            b.Property(x => x.Status)
                .HasConversion<int>()
                .HasDefaultValue(PurchaseOrderStatus.Draft)
                .IsRequired();

            b.Property(x => x.Currency)
                .IsRequired()
                .HasMaxLength(PurchaseOrderConsts.MaxCurrencyLength);

            b.Property(x => x.Notes)
                .HasMaxLength(PurchaseOrderConsts.MaxNotesLength)
                .IsRequired(false);

            b.Property(x => x.ApprovedByUserId)
                .IsRequired(false);

            b.Property(x => x.ApprovedAt)
                .IsRequired(false);

            b.Property(x => x.TotalNetAmount)
                .HasPrecision(18, 2)
                .HasDefaultValue(0);

            b.Property(x => x.TotalTaxAmount)
                .HasPrecision(18, 2)
                .HasDefaultValue(0);

            /* ========================================
             * RELATIONSHIPS
             * ======================================== */

            // Tedarikçi silinemez - geçmiş siparişler raporlama/mutabakat için korunmalı (bkz.
            // SupplierIngredient ile aynı gerekçe).
            b.HasOne<Supplier>()
                .WithMany()
                .HasForeignKey(x => x.SupplierId)
                .OnDelete(DeleteBehavior.Restrict);

            /* ========================================
             * INDEXES
             * ======================================== */

            b.HasIndex(x => new { x.TenantId, x.OrganizationUnitId });

            // Sipariş numarası tenant sınırları içinde benzersizdir; soft-delete edilmiş kayıtlar hariçtir.
            b.HasIndex(x => new { x.TenantId, x.OrderNumber })
                .IsUnique()
                .HasFilter("[IsDeleted] = 0")
                .HasDatabaseName("IX_PurchaseOrders_TenantId_OrderNumber");

            b.HasIndex(x => x.SupplierId)
                .HasDatabaseName("IX_PurchaseOrders_SupplierId");

            b.HasIndex(x => x.Status)
                .HasDatabaseName("IX_PurchaseOrders_Status");

            /* ========================================
             * OWNED COLLECTION: Lines
             * ======================================== */

            b.OwnsMany(x => x.Lines, line =>
            {
                line.ToTable(
                    InventoryDbProperties.DbTablePrefix + "PurchaseOrderLines",
                    InventoryDbProperties.DbSchema
                );

                line.WithOwner().HasForeignKey("PurchaseOrderId");

                line.HasKey(x => x.Id);
                // Satırı yalnız bulut oluşturur; kutuya aynı kimlikle iner. Kimlik bu yüzden iki
                // veritabanında aynıdır ve kutudan gelen sipariş satırı onunla eşlenir.
                line.Property(x => x.Id).ValueGeneratedOnAdd().IsSyncMatchKey();

                line.Property(x => x.IngredientDefinitionId)
                    .IsRequired();

                line.Property(x => x.Quantity)
                    .HasPrecision(18, 4)
                    .IsRequired();

                line.Property(x => x.PurchaseUnitCode)
                    .IsRequired()
                    .HasMaxLength(SupplierIngredientConsts.MaxPurchaseUnitCodeLength);

                line.Property(x => x.UnitPrice)
                    .HasPrecision(18, 4)
                    .IsRequired();

                line.Property(x => x.TaxRate)
                    .HasPrecision(5, 2)
                    .IsRequired();

                line.Property(x => x.LineNetAmount)
                    .HasPrecision(18, 2)
                    .IsRequired();

                line.Property(x => x.LineTaxAmount)
                    .HasPrecision(18, 2)
                    .IsRequired();

                // Mal kabul edilen miktarın satır bazında takibi. Quantity ile
                // aynı hassasiyette (18,4) olmalı, aksi halde varsayılan (18,2) hassasiyet
                // RemainingQuantity karşılaştırmalarında sessiz yuvarlama hatasına yol açar.
                line.Property(x => x.ReceivedQuantity)
                    .HasPrecision(18, 4)
                    .HasDefaultValue(0);

                line.HasOne<IngredientDefinition>()
                    .WithMany()
                    .HasForeignKey(x => x.IngredientDefinitionId)
                    .OnDelete(DeleteBehavior.Restrict);

                line.HasIndex("PurchaseOrderId")
                    .HasDatabaseName("IX_PurchaseOrderLines_PurchaseOrderId");

                line.HasIndex(x => x.IngredientDefinitionId)
                    .HasDatabaseName("IX_PurchaseOrderLines_IngredientDefinitionId");
            });

            // Soft delete filtresi (ABP otomatik ekler)
            //b.HasQueryFilter(x => !x.IsDeleted);
        });

        builder.Entity<GoodsReceipt>(b =>
        {
            //Configure table & schema name
            b.ToTable(InventoryDbProperties.DbTablePrefix + "GoodsReceipts", InventoryDbProperties.DbSchema);

            b.ConfigureByConvention();

            /* ========================================
             * SCALAR PROPERTIES
             * ======================================== */

            b.Property(x => x.PurchaseOrderId)
                .IsRequired();

            b.Property(x => x.ReceiptDate)
                .IsRequired();

            b.Property(x => x.DocumentNumber)
                .IsRequired()
                .HasMaxLength(GoodsReceiptConsts.MaxDocumentNumberLength);

            b.Property(x => x.Notes)
                .HasMaxLength(GoodsReceiptConsts.MaxNotesLength)
                .IsRequired(false);

            b.Property(x => x.TotalNetAmount)
                .HasPrecision(18, 2)
                .HasDefaultValue(0);

            b.Property(x => x.TotalTaxAmount)
                .HasPrecision(18, 2)
                .HasDefaultValue(0);

            /* ========================================
             * RELATIONSHIPS
             * ======================================== */

            // Sipariş silinemez - geçmiş mal kabulleri raporlama/mutabakat için korunmalı (bkz.
            // PurchaseOrder -> Supplier ile aynı gerekçe).
            b.HasOne<PurchaseOrder>()
                .WithMany()
                .HasForeignKey(x => x.PurchaseOrderId)
                .OnDelete(DeleteBehavior.Restrict);

            /* ========================================
             * INDEXES
             * ======================================== */

            b.HasIndex(x => new { x.TenantId, x.OrganizationUnitId });

            b.HasIndex(x => x.PurchaseOrderId)
                .HasDatabaseName("IX_GoodsReceipts_PurchaseOrderId");

            b.HasIndex(x => x.DocumentNumber)
                .HasDatabaseName("IX_GoodsReceipts_DocumentNumber");

            /* ========================================
             * OWNED COLLECTION: Lines
             * ======================================== */

            b.OwnsMany(x => x.Lines, line =>
            {
                line.ToTable(
                    InventoryDbProperties.DbTablePrefix + "GoodsReceiptLines",
                    InventoryDbProperties.DbSchema
                );

                line.WithOwner().HasForeignKey("GoodsReceiptId");

                line.HasKey(x => x.Id);
                line.Property(x => x.Id).ValueGeneratedOnAdd();

                // Yukarı kanal projeksiyonu satırı Id ile değil bununla bulur; Id her veritabanında
                // ayrı üretilir.
                line.Property(x => x.LineKey)
                    .IsRequired()
                    .IsSyncMatchKey();
                line.HasIndex("GoodsReceiptId", "LineKey")
                    .IsUnique();

                line.Property(x => x.PurchaseOrderLineId)
                    .IsRequired();

                line.Property(x => x.IngredientDefinitionId)
                    .IsRequired();

                line.Property(x => x.Quantity)
                    .HasPrecision(18, 4)
                    .IsRequired();

                line.Property(x => x.PurchaseUnitCode)
                    .IsRequired()
                    .HasMaxLength(SupplierIngredientConsts.MaxPurchaseUnitCodeLength);

                line.Property(x => x.UnitPrice)
                    .HasPrecision(18, 4)
                    .IsRequired();

                line.Property(x => x.TaxRate)
                    .HasPrecision(5, 2)
                    .IsRequired();

                line.Property(x => x.LineNetAmount)
                    .HasPrecision(18, 2)
                    .IsRequired();

                line.Property(x => x.LineTaxAmount)
                    .HasPrecision(18, 2)
                    .IsRequired();

                line.Property(x => x.PriceDeviationPercent)
                    .HasPrecision(9, 2)
                    .IsRequired(false);

                // Opsiyonel parti no/SKT (InventoryManager.AddStockAsync'e geçirilir).
                line.Property(x => x.BatchNumber)
                    .HasMaxLength(StockBatchConsts.MaxBatchNumberLength)
                    .IsRequired(false);

                line.Property(x => x.ExpirationDate)
                    .IsRequired(false);

                line.HasOne<IngredientDefinition>()
                    .WithMany()
                    .HasForeignKey(x => x.IngredientDefinitionId)
                    .OnDelete(DeleteBehavior.Restrict);

                line.HasIndex("GoodsReceiptId")
                    .HasDatabaseName("IX_GoodsReceiptLines_GoodsReceiptId");

                line.HasIndex(x => x.IngredientDefinitionId)
                    .HasDatabaseName("IX_GoodsReceiptLines_IngredientDefinitionId");

                line.HasIndex(x => x.PurchaseOrderLineId)
                    .HasDatabaseName("IX_GoodsReceiptLines_PurchaseOrderLineId");
            });

            // Soft delete filtresi (ABP otomatik ekler)
            //b.HasQueryFilter(x => !x.IsDeleted);
        });

        builder.Entity<SupplierReturn>(b =>
        {
            //Configure table & schema name
            b.ToTable(InventoryDbProperties.DbTablePrefix + "SupplierReturns", InventoryDbProperties.DbSchema);

            b.ConfigureByConvention();

            /* ========================================
             * SCALAR PROPERTIES
             * ======================================== */

            b.Property(x => x.GoodsReceiptId)
                .IsRequired();

            b.Property(x => x.SupplierId)
                .IsRequired();

            b.Property(x => x.ReturnDate)
                .IsRequired();

            b.Property(x => x.DocumentNumber)
                .IsRequired()
                .HasMaxLength(SupplierReturnConsts.MaxDocumentNumberLength);

            b.Property(x => x.Notes)
                .HasMaxLength(SupplierReturnConsts.MaxNotesLength)
                .IsRequired(false);

            b.Property(x => x.TotalAmount)
                .HasPrecision(18, 2)
                .HasDefaultValue(0);

            /* ========================================
             * RELATIONSHIPS
             * ======================================== */

            // GoodsReceipt/Supplier silinemez - geçmiş iadeler raporlama/mutabakat için korunmalı
            // (bkz. GoodsReceipt -> PurchaseOrder ile aynı gerekçe).
            b.HasOne<GoodsReceipt>()
                .WithMany()
                .HasForeignKey(x => x.GoodsReceiptId)
                .OnDelete(DeleteBehavior.Restrict);

            b.HasOne<Supplier>()
                .WithMany()
                .HasForeignKey(x => x.SupplierId)
                .OnDelete(DeleteBehavior.Restrict);

            /* ========================================
             * INDEXES
             * ======================================== */

            b.HasIndex(x => new { x.TenantId, x.OrganizationUnitId });

            b.HasIndex(x => x.GoodsReceiptId)
                .HasDatabaseName("IX_SupplierReturns_GoodsReceiptId");

            b.HasIndex(x => x.SupplierId)
                .HasDatabaseName("IX_SupplierReturns_SupplierId");

            b.HasIndex(x => x.DocumentNumber)
                .HasDatabaseName("IX_SupplierReturns_DocumentNumber");

            /* ========================================
             * OWNED COLLECTION: Lines
             * ======================================== */

            b.OwnsMany(x => x.Lines, line =>
            {
                line.ToTable(
                    InventoryDbProperties.DbTablePrefix + "SupplierReturnLines",
                    InventoryDbProperties.DbSchema
                );

                line.WithOwner().HasForeignKey("SupplierReturnId");

                line.HasKey(x => x.Id);
                line.Property(x => x.Id).ValueGeneratedOnAdd();

                // Yukarı kanal projeksiyonu satırı Id ile değil bununla bulur; Id her veritabanında
                // ayrı üretilir.
                line.Property(x => x.LineKey)
                    .IsRequired()
                    .IsSyncMatchKey();
                line.HasIndex("SupplierReturnId", "LineKey")
                    .IsUnique();

                line.Property(x => x.GoodsReceiptLineId)
                    .IsRequired();

                line.Property(x => x.GoodsReceiptLineKey)
                    .IsRequired(false);

                line.Property(x => x.IngredientDefinitionId)
                    .IsRequired();

                line.Property(x => x.Quantity)
                    .HasPrecision(18, 4)
                    .IsRequired();

                line.Property(x => x.PurchaseUnitCode)
                    .IsRequired()
                    .HasMaxLength(SupplierIngredientConsts.MaxPurchaseUnitCodeLength);

                line.Property(x => x.UnitCostAtReceipt)
                    .HasPrecision(18, 4)
                    .IsRequired();

                line.Property(x => x.ReasonType)
                    .IsRequired();

                line.Property(x => x.ReasonNote)
                    .HasMaxLength(SupplierReturnConsts.MaxReasonNoteLength)
                    .IsRequired(false);

                line.Property(x => x.LineAmount)
                    .HasPrecision(18, 2)
                    .IsRequired();

                line.HasOne<IngredientDefinition>()
                    .WithMany()
                    .HasForeignKey(x => x.IngredientDefinitionId)
                    .OnDelete(DeleteBehavior.Restrict);

                line.HasIndex("SupplierReturnId")
                    .HasDatabaseName("IX_SupplierReturnLines_SupplierReturnId");

                line.HasIndex(x => x.IngredientDefinitionId)
                    .HasDatabaseName("IX_SupplierReturnLines_IngredientDefinitionId");

                line.HasIndex(x => x.GoodsReceiptLineId)
                    .HasDatabaseName("IX_SupplierReturnLines_GoodsReceiptLineId");
            });

            // Soft delete filtresi (ABP otomatik ekler)
            //b.HasQueryFilter(x => !x.IsDeleted);
        });

        builder.Entity<StockCount>(b =>
        {
            //Configure table & schema name
            b.ToTable(InventoryDbProperties.DbTablePrefix + "StockCounts", InventoryDbProperties.DbSchema);

            b.ConfigureByConvention();

            /* ========================================
             * SCALAR PROPERTIES
             * ======================================== */

            b.Property(x => x.CountNumber)
                .IsRequired()
                .HasMaxLength(StockCountConsts.MaxCountNumberLength);

            b.Property(x => x.Status)
                .HasConversion<int>()
                .HasDefaultValue(StockCountStatus.Draft)
                .IsRequired();

            b.Property(x => x.IsFullCount)
                .IsRequired();

            b.Property(x => x.SnapshotTime)
                .IsRequired(false);

            b.Property(x => x.Notes)
                .HasMaxLength(StockCountConsts.MaxNotesLength)
                .IsRequired(false);

            b.Property(x => x.ApprovedByUserId)
                .IsRequired(false);

            b.Property(x => x.ApprovedAt)
                .IsRequired(false);

            // Private property, EF Core'a string-tabanlı Property() ile mapleniyor
            // (ConfigureByConvention yalnızca public property'leri otomatik yakalar). Yalnızca kısmi
            // sayımda dolu; sorgulanmaz, tek okuyucusu StockCountAppService.StartAsync.
            b.Property<string>("ScopeIngredientIdsCsv")
                .HasColumnName("ScopeIngredientIds")
                .IsRequired(false);

            /* ========================================
             * INDEXES
             * ======================================== */

            b.HasIndex(x => new { x.TenantId, x.OrganizationUnitId });

            // Sayım numarası tenant sınırları içinde benzersizdir; soft-delete edilmiş kayıtlar hariçtir.
            b.HasIndex(x => new { x.TenantId, x.CountNumber })
                .IsUnique()
                .HasFilter("[IsDeleted] = 0")
                .HasDatabaseName("IX_StockCounts_TenantId_CountNumber");

            b.HasIndex(x => x.Status)
                .HasDatabaseName("IX_StockCounts_Status");

            /* ========================================
             * OWNED COLLECTION: Lines
             * ======================================== */

            b.OwnsMany(x => x.Lines, line =>
            {
                line.ToTable(
                    InventoryDbProperties.DbTablePrefix + "StockCountLines",
                    InventoryDbProperties.DbSchema
                );

                line.WithOwner().HasForeignKey("StockCountId");

                line.HasKey(x => x.Id);
                line.Property(x => x.Id).ValueGeneratedOnAdd();

                // Yukarı kanal projeksiyonu satırı Id ile değil bununla bulur; Id her veritabanında
                // ayrı üretilir.
                line.Property(x => x.LineKey)
                    .IsRequired()
                    .IsSyncMatchKey();
                line.HasIndex("StockCountId", "LineKey")
                    .IsUnique();

                line.Property(x => x.IngredientId)
                    .IsRequired();

                line.Property(x => x.TheoreticalQuantity)
                    .HasPrecision(18, 4)
                    .IsRequired();

                line.Property(x => x.ActualQuantity)
                    .HasPrecision(18, 4)
                    .IsRequired(false);

                line.Property(x => x.UnitCostAtSnapshot)
                    .HasPrecision(18, 4)
                    .IsRequired();

                // Ingredient (şube stok kaydı) silinemez - geçmiş sayım satırları raporlama için
                // korunmalı (bkz. PurchaseOrderLine -> IngredientDefinition ile aynı gerekçe).
                line.HasOne<Ingredient>()
                    .WithMany()
                    .HasForeignKey(x => x.IngredientId)
                    .OnDelete(DeleteBehavior.Restrict);

                line.HasIndex("StockCountId")
                    .HasDatabaseName("IX_StockCountLines_StockCountId");

                line.HasIndex(x => x.IngredientId)
                    .HasDatabaseName("IX_StockCountLines_IngredientId");
            });

            // Soft delete filtresi (ABP otomatik ekler)
            //b.HasQueryFilter(x => !x.IsDeleted);
        });

        builder.Entity<StockTransfer>(b =>
        {
            //Configure table & schema name
            b.ToTable(InventoryDbProperties.DbTablePrefix + "StockTransfers", InventoryDbProperties.DbSchema);

            b.ConfigureByConvention();

            /* ========================================
             * SCALAR PROPERTIES
             * ======================================== */

            b.Property(x => x.SourceOrganizationUnitId)
                .IsRequired();

            b.Property(x => x.DestinationOrganizationUnitId)
                .IsRequired();

            b.Property(x => x.TransferNumber)
                .IsRequired()
                .HasMaxLength(StockTransferConsts.MaxTransferNumberLength);

            b.Property(x => x.Status)
                .HasConversion<int>()
                .HasDefaultValue(StockTransferStatus.Draft)
                .IsRequired();

            b.Property(x => x.SentAt)
                .IsRequired(false);

            b.Property(x => x.SentByUserId)
                .IsRequired(false);

            b.Property(x => x.ReceivedAt)
                .IsRequired(false);

            b.Property(x => x.ReceivedByUserId)
                .IsRequired(false);

            b.Property(x => x.CancelledAt)
                .IsRequired(false);

            b.Property(x => x.Notes)
                .HasMaxLength(StockTransferConsts.MaxNotesLength)
                .IsRequired(false);

            /* ========================================
             * INDEXES
             * ======================================== */

            b.HasIndex(x => x.TenantId);

            // Transfer numarası tenant sınırları içinde benzersizdir; soft-delete edilmiş kayıtlar hariçtir.
            b.HasIndex(x => new { x.TenantId, x.TransferNumber })
                .IsUnique()
                .HasFilter("[IsDeleted] = 0")
                .HasDatabaseName("IX_StockTransfers_TenantId_TransferNumber");

            // StockTransfer IMultiOrganizationUnit UYGULAMADIĞINDAN (bkz. entity XML doc) otomatik
            // OU filtresi yok - görünürlük sorgusu (bkz. IStockTransferRepository) bu iki index'i
            // "kaynak VEYA hedef eşleşiyor mu" şeklinde kullanır.
            b.HasIndex(x => x.SourceOrganizationUnitId)
                .HasDatabaseName("IX_StockTransfers_SourceOrganizationUnitId");

            b.HasIndex(x => x.DestinationOrganizationUnitId)
                .HasDatabaseName("IX_StockTransfers_DestinationOrganizationUnitId");

            b.HasIndex(x => x.Status)
                .HasDatabaseName("IX_StockTransfers_Status");

            /* ========================================
             * OWNED COLLECTION: Lines
             * ======================================== */

            b.OwnsMany(x => x.Lines, line =>
            {
                line.ToTable(
                    InventoryDbProperties.DbTablePrefix + "StockTransferLines",
                    InventoryDbProperties.DbSchema
                );

                line.WithOwner().HasForeignKey("StockTransferId");

                line.HasKey(x => x.Id);
                line.Property(x => x.Id).ValueGeneratedOnAdd();

                // Yukarı kanal projeksiyonu satırı Id ile değil bununla bulur; Id her veritabanında
                // ayrı üretilir.
                line.Property(x => x.LineKey)
                    .IsRequired()
                    .IsSyncMatchKey();
                line.HasIndex("StockTransferId", "LineKey")
                    .IsUnique();

                line.Property(x => x.IngredientDefinitionId)
                    .IsRequired();

                line.Property(x => x.SentQuantity)
                    .HasPrecision(18, 4)
                    .IsRequired();

                line.Property(x => x.ReceivedQuantity)
                    .HasPrecision(18, 4)
                    .IsRequired(false);

                line.Property(x => x.UnitCode)
                    .IsRequired()
                    .HasMaxLength(StockTransferConsts.MaxUnitCodeLength);

                line.Property(x => x.UnitCostAtSend)
                    .HasPrecision(18, 4)
                    .HasDefaultValue(0);

                // StockBatchAllocationSnapshot listesinin JSON serileştirmesi
                // (SourceBatchAllocations, [NotMapped] olduğundan burada haritalanmaz). Açık bir
                // HasColumnType VERİLMEZ - "nvarchar(max)" SQL Server'a özgüdür ve SQLite (test
                // host'u) bunu "(max)" kısmında sözdizimi hatasıyla reddeder; sınırsız uzunluk
                // için MaxLength belirtmeden bırakmak her iki sağlayıcıda da doğru varsayılana
                // (nvarchar(max) / TEXT) düşer.
                line.Property(x => x.SourceBatchAllocationsJson)
                    .IsRequired(false);

                // IngredientDefinition (tanım) silinemez - geçmiş transfer satırları raporlama için
                // korunmalı (bkz. PurchaseOrderLine ile aynı gerekçe). Ingredient.Id DEĞİL, çünkü
                // kaynak/hedef şubede aynı tanım için farklı Ingredient satırları vardır.
                line.HasOne<IngredientDefinition>()
                    .WithMany()
                    .HasForeignKey(x => x.IngredientDefinitionId)
                    .OnDelete(DeleteBehavior.Restrict);

                line.HasIndex("StockTransferId")
                    .HasDatabaseName("IX_StockTransferLines_StockTransferId");

                line.HasIndex(x => x.IngredientDefinitionId)
                    .HasDatabaseName("IX_StockTransferLines_IngredientDefinitionId");
            });

            // Soft delete filtresi (ABP otomatik ekler)
            //b.HasQueryFilter(x => !x.IsDeleted);
        });

        builder.Entity<ProductionOrder>(b =>
        {
            //Configure table & schema name
            b.ToTable(InventoryDbProperties.DbTablePrefix + "ProductionOrders", InventoryDbProperties.DbSchema);

            b.ConfigureByConvention();

            /* ========================================
             * SCALAR PROPERTIES
             * ======================================== */

            b.Property(x => x.RecipeId)
                .IsRequired();

            b.Property(x => x.OutputIngredientDefinitionId)
                .IsRequired();

            b.Property(x => x.ProductionNumber)
                .IsRequired()
                .HasMaxLength(ProductionOrderConsts.MaxProductionNumberLength);

            b.Property(x => x.ProducedAt)
                .IsRequired();

            b.Property(x => x.TargetQuantity)
                .HasPrecision(18, 4)
                .IsRequired();

            b.Property(x => x.ActualQuantity)
                .HasPrecision(18, 4)
                .IsRequired();

            b.Property(x => x.PortionUnit)
                .IsRequired()
                .HasMaxLength(ProductionOrderConsts.MaxPortionUnitLength);

            b.Property(x => x.UnitCost)
                .HasPrecision(18, 4)
                .HasDefaultValue(0);

            b.Property(x => x.TotalComponentCost)
                .HasPrecision(18, 2)
                .HasDefaultValue(0);

            b.Property(x => x.Currency)
                .IsRequired()
                .HasMaxLength(ProductionOrderConsts.MaxCurrencyLength);

            b.Property(x => x.Notes)
                .HasMaxLength(ProductionOrderConsts.MaxNotesLength)
                .IsRequired(false);

            /* ========================================
             * RELATIONSHIPS
             * ======================================== */

            // RecipeId'ye KASITLI OLARAK DB-seviyesi FK YOK: Recipe başka modülün tipidir ve iki model
            // yalnız production'daki WebDbContext'te birleşir. Test modülleri InventoryDbContext'i TEK
            // BAŞINA kurduğu için HasOne<Recipe>() Recipe'yi eksik yapılandırmayla modele sokar ve EF
            // modeli doğrulayamaz (ExtraPropertyDictionary için PK bulunamaz). Referans bütünlüğünü
            // ProductionOrderAppService (_recipeRepository.GetAsync) sağlar.
            b.HasOne<IngredientDefinition>()
                .WithMany()
                .HasForeignKey(x => x.OutputIngredientDefinitionId)
                .OnDelete(DeleteBehavior.Restrict);

            /* ========================================
             * INDEXES
             * ======================================== */

            b.HasIndex(x => new { x.TenantId, x.OrganizationUnitId });

            b.HasIndex(x => x.RecipeId)
                .HasDatabaseName("IX_ProductionOrders_RecipeId");

            b.HasIndex(x => x.OutputIngredientDefinitionId)
                .HasDatabaseName("IX_ProductionOrders_OutputIngredientDefinitionId");

            // Üretim numarası tenant sınırları içinde benzersizdir; soft-delete edilmiş kayıtlar hariçtir.
            b.HasIndex(x => new { x.TenantId, x.ProductionNumber })
                .IsUnique()
                .HasFilter("[IsDeleted] = 0")
                .HasDatabaseName("IX_ProductionOrders_TenantId_ProductionNumber");

            /* ========================================
             * OWNED COLLECTION: Lines
             * ======================================== */

            b.OwnsMany(x => x.Lines, line =>
            {
                line.ToTable(
                    InventoryDbProperties.DbTablePrefix + "ProductionOrderLines",
                    InventoryDbProperties.DbSchema
                );

                line.WithOwner().HasForeignKey("ProductionOrderId");

                line.HasKey(x => x.Id);
                line.Property(x => x.Id).ValueGeneratedOnAdd();

                // Yukarı kanal projeksiyonu satırı Id ile değil bununla bulur; Id her veritabanında
                // ayrı üretilir.
                line.Property(x => x.LineKey)
                    .IsRequired()
                    .IsSyncMatchKey();
                line.HasIndex("ProductionOrderId", "LineKey")
                    .IsUnique();

                line.Property(x => x.IngredientDefinitionId)
                    .IsRequired();

                line.Property(x => x.UnitCode)
                    .IsRequired()
                    .HasMaxLength(ProductionOrderConsts.MaxUnitCodeLength);

                line.Property(x => x.NetQuantity)
                    .HasPrecision(18, 4)
                    .IsRequired();

                line.Property(x => x.WasteRate)
                    .HasPrecision(5, 2)
                    .IsRequired();

                line.Property(x => x.GrossQuantity)
                    .HasPrecision(18, 4)
                    .IsRequired();

                line.Property(x => x.UnitCost)
                    .HasPrecision(18, 4)
                    .IsRequired();

                line.Property(x => x.TotalCost)
                    .HasPrecision(18, 4)
                    .IsRequired();

                line.HasOne<IngredientDefinition>()
                    .WithMany()
                    .HasForeignKey(x => x.IngredientDefinitionId)
                    .OnDelete(DeleteBehavior.Restrict);

                line.HasIndex("ProductionOrderId")
                    .HasDatabaseName("IX_ProductionOrderLines_ProductionOrderId");

                line.HasIndex(x => x.IngredientDefinitionId)
                    .HasDatabaseName("IX_ProductionOrderLines_IngredientDefinitionId");
            });

            // Soft delete filtresi (ABP otomatik ekler)
            //b.HasQueryFilter(x => !x.IsDeleted);
        });

        builder.Entity<StockBatch>(b =>
        {
            //Configure table & schema name
            b.ToTable(InventoryDbProperties.DbTablePrefix + "StockBatches", InventoryDbProperties.DbSchema);

            b.ConfigureByConvention();

            /* ========================================
             * SCALAR PROPERTIES
             * ======================================== */

            b.Property(x => x.IngredientId)
                .IsRequired();

            b.Property(x => x.BatchNumber)
                .HasMaxLength(StockBatchConsts.MaxBatchNumberLength)
                .IsRequired(false);

            b.Property(x => x.ExpirationDate)
                .IsRequired(false);

            b.Property(x => x.Quantity)
                .HasPrecision(18, 4)
                .HasDefaultValue(0);

            b.Property(x => x.ReceivedAt)
                .IsRequired();

            /* ========================================
             * RELATIONSHIPS
             * ======================================== */

            b.HasOne<Ingredient>()
                .WithMany()
                .HasForeignKey(x => x.IngredientId)
                .OnDelete(DeleteBehavior.Restrict);

            /* ========================================
             * INDEXES
             * ======================================== */

            // FEFO sıralı sorgu için (bkz. IStockBatchRepository.GetFefoOrderedWithStockAsync)
            b.HasIndex(x => new { x.IngredientId, x.ExpirationDate })
                .HasDatabaseName("IX_StockBatches_IngredientId_ExpirationDate");

            // Aynı parti no + SKT'ye tekrar mal kabul edildiğinde mevcut satırı bulmak için
            // (bkz. InventoryManager.GetOrCreateBatchAsync)
            b.HasIndex(x => new { x.IngredientId, x.BatchNumber, x.ExpirationDate })
                .HasDatabaseName("IX_StockBatches_IngredientId_BatchNumber_ExpirationDate");

            // Şube bazlı "yaklaşan/geçen SKT" raporu için (bkz. IStockBatchRepository.GetExpiringAsync)
            b.HasIndex(x => new { x.OrganizationUnitId, x.ExpirationDate })
                .HasDatabaseName("IX_StockBatches_OrganizationUnitId_ExpirationDate");

            // Soft delete filtresi (ABP otomatik ekler)
            //b.HasQueryFilter(x => !x.IsDeleted);
        });

        builder.Entity<IngredientCostHistory>(b =>
        {
            //Configure table & schema name
            b.ToTable(InventoryDbProperties.DbTablePrefix + "IngredientCostHistories", InventoryDbProperties.DbSchema);

            b.ConfigureByConvention();

            /* ========================================
             * SCALAR PROPERTIES
             * ======================================== */

            b.Property(x => x.IngredientId)
                .IsRequired();

            b.Property(x => x.IngredientDefinitionId)
                .IsRequired();

            b.Property(x => x.OldUnitCost)
                .HasPrecision(18, 4)
                .IsRequired();

            b.Property(x => x.NewUnitCost)
                .HasPrecision(18, 4)
                .IsRequired();

            b.Property(x => x.Currency)
                .IsRequired()
                .HasMaxLength(3);

            b.Property(x => x.ReferenceNumber)
                .HasMaxLength(StockTransactionConsts.MaxReferenceNumberLength)
                .IsRequired(false);

            b.Property(x => x.TransactionType)
                .IsRequired(false);

            /* ========================================
             * RELATIONSHIPS
             * ======================================== */

            // IngredientCostHistory -> Ingredient (many-to-one) - geçmişe dönük kayıt, Restrict.
            b.HasOne<Ingredient>()
                .WithMany()
                .HasForeignKey(x => x.IngredientId)
                .OnDelete(DeleteBehavior.Restrict);

            // IngredientCostHistory -> IngredientDefinition (many-to-one, denormalize edilmiş
            // rapor alanı) - tanım silinmez ama yine de Restrict.
            b.HasOne<IngredientDefinition>()
                .WithMany()
                .HasForeignKey(x => x.IngredientDefinitionId)
                .OnDelete(DeleteBehavior.Restrict);

            /* ========================================
             * INDEXES
             * ======================================== */

            // Trend/"en çok zamlanan malzemeler" raporu için (bkz. IIngredientCostHistoryRepository.GetListAsync)
            b.HasIndex(x => new { x.OrganizationUnitId, x.IngredientDefinitionId, x.CreationTime })
                .HasDatabaseName("IX_IngredientCostHistories_OrganizationUnitId_IngredientDefinitionId_CreationTime");

            b.HasIndex(x => x.IngredientId)
                .HasDatabaseName("IX_IngredientCostHistories_IngredientId");

            // Soft delete filtresi (ABP otomatik ekler)
            //b.HasQueryFilter(x => !x.IsDeleted);
        });

        builder.Entity<OrderLineConsumptionPlan>(b =>
        {
            b.ToTable(InventoryDbProperties.DbTablePrefix + "OrderLineConsumptionPlans", InventoryDbProperties.DbSchema);
            b.ConfigureByConvention();
            b.HasIndex(x => new { x.TenantId, x.OrganizationUnitId, x.OrderId, x.OrderLineId })
                .IsUnique()
                .HasFilter("[IsDeleted] = 0")
                .HasDatabaseName("IX_OrderLineConsumptionPlans_Scope_Order_Line");

            // Order başka modülün aggregate'ıdır; modüller arası DB FK bilerek kurulmaz.
            b.OwnsMany(x => x.RecipeBindings, binding =>
            {
                binding.ToTable(InventoryDbProperties.DbTablePrefix + "OrderLineRecipeBindings", InventoryDbProperties.DbSchema);
                binding.WithOwner().HasForeignKey("OrderLineConsumptionPlanId");
                binding.HasKey(x => x.Id);
                binding.Property(x => x.Id).ValueGeneratedNever();
                binding.HasIndex("OrderLineConsumptionPlanId", nameof(OrderLineRecipeBinding.RecipeId));
            });

            b.OwnsMany(x => x.Requirements, requirement =>
            {
                requirement.ToTable(InventoryDbProperties.DbTablePrefix + "OrderLineConsumptionRequirements", InventoryDbProperties.DbSchema);
                requirement.WithOwner().HasForeignKey("OrderLineConsumptionPlanId");
                requirement.HasKey(x => x.Id);
                requirement.Property(x => x.Id).ValueGeneratedNever();
                requirement.Property(x => x.Quantity).HasPrecision(18, 6);
                requirement.Property(x => x.UnitCode).HasMaxLength(20).IsRequired();
                requirement.HasIndex("OrderLineConsumptionPlanId", nameof(OrderLineConsumptionRequirement.IngredientDefinitionId));
            });
        });
    }
}
