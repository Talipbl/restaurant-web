using Restaurant.Shared.Organizations;
using System;
using System.Collections.Generic;
using Volo.Abp;
using Volo.Abp.Domain.Entities.Auditing;
using Volo.Abp.MultiTenancy;

namespace Restaurant.Inventory.Entities
{
    /// <summary>
    /// Bir <see cref="IngredientDefinition"/>'ın belirli bir şubedeki stok/maliyet kaydı.
    /// İsim/kod/temel birim/birim dönüşümleri gibi tanım bilgileri artık burada değil,
    /// <see cref="IngredientDefinition"/> üzerinde tutulur.
    /// </summary>
    public class Ingredient : FullAuditedAggregateRoot<Guid>, IMultiTenant, IMultiOrganizationUnit
    {
        public Guid IngredientDefinitionId { get; private set; }

        // Stok seviyeleri (BaseUnit cinsinden)
        public decimal CurrentStock { get; private set; }
        public decimal ReorderPoint { get; private set; }
        public decimal? TargetStockLevel { get; private set; }

        // Maliyet (BaseUnit başına)
        public decimal UnitCost { get; private set; }
        public string Currency { get; private set; }
        /// <summary>
        /// Fire oranı (%)
        /// Örn: 10 = %10 fire
        /// </summary>
        public decimal WasteRate { get; private set; }
        // Tedarik
        public Guid? PreferredSupplierId { get; private set; }
        public int? LeadTimeDays { get; private set; }

        public bool IsActive { get; private set; }

        // Navigation properties
        public virtual Supplier? PreferredSupplier { get; private set; }
        public virtual ICollection<StockTransaction> StockTransactions { get; private set; }

        public Guid? TenantId { get; set; }

        public Guid OrganizationUnitId { get; set; }

        protected Ingredient()
        {
            StockTransactions = new List<StockTransaction>();
        }

        public Ingredient(
            Guid id,
            Guid ingredientDefinitionId,
            decimal unitCost,
            string currency = "TRY",
            decimal wasteRate = 0
        ) : base(id)
        {
            IngredientDefinitionId = ingredientDefinitionId;

            SetUnitCost(unitCost, currency);
            SetWasteRate(wasteRate);

            CurrentStock = 0;
            ReorderPoint = 0;
            IsActive = true;

            StockTransactions = new List<StockTransaction>();
        }

        public void SetUnitCost(decimal cost, string currency)
        {
            if (cost < 0)
                throw new ArgumentException("Unit cost cannot be negative");

            UnitCost = cost;
            Currency = currency;
        }

        public void SetWasteRate(decimal wasteRate)
        {
            if (wasteRate < 0 || wasteRate >= 100)
            {
                throw new BusinessException(InventoryErrorCodes.InvalidWasteRate)
                    .WithData("WasteRate", wasteRate);
            }

            WasteRate = wasteRate;
        }

        /// <summary>
        /// Stok düzeltme (BaseUnit cinsinden). Birim dönüşümü gerekiyorsa çağıran taraf
        /// (bkz. InventoryManager), ilgili IngredientDefinition üzerinden miktarı önce
        /// BaseUnit'e çevirmelidir.
        /// </summary>
        public void AdjustStock(decimal quantityInBaseUnit, string reason, bool allowNegative = false)
        {
            var previousStock = CurrentStock;
            CurrentStock += quantityInBaseUnit;

            if (!allowNegative && CurrentStock < 0)
            {
                throw new InvalidOperationException($"Stock cannot be negative. Current: {previousStock}, Adjustment: {quantityInBaseUnit}");
            }
        }

        public bool IsBelowReorderPoint()
        {
            return CurrentStock <= ReorderPoint;
        }

        /// <summary>
        /// Kritik seviyenin altındayken önerilen sipariş miktarı: hedef stok seviyesine (tanımlı
        /// değilse ReorderPoint'e) ulaşmak için gereken miktar. Zaten hedefin üzerindeyse 0 döner.
        /// </summary>
        public decimal CalculateSuggestedOrderQuantity()
        {
            var target = TargetStockLevel ?? ReorderPoint;
            var suggested = target - CurrentStock;
            return suggested > 0 ? suggested : 0;
        }

        public decimal CalculateTotalValue()
        {
            return CurrentStock * UnitCost;
        }

        public void SetReorderPoint(decimal reorderPoint)
        {
            if (reorderPoint < 0)
                throw new ArgumentException("Reorder point cannot be negative");
            ReorderPoint = reorderPoint;
        }

        public void SetPreferredSupplier(Guid? supplierId)
        {
            PreferredSupplierId = supplierId;
        }

        public void SetLeadTime(int? leadTimeDays)
        {
            if (leadTimeDays < 0)
                throw new ArgumentException("Lead time cannot be negative");
            LeadTimeDays = leadTimeDays;
        }

        public void SetTargetStockLevel(decimal? targetStockLevel)
        {
            if (targetStockLevel < 0)
                throw new ArgumentException("Target stock level cannot be negative");
            TargetStockLevel = targetStockLevel;
        }

        public void Activate()
        {
            IsActive = true;
        }

        public void Deactivate()
        {
            IsActive = false;
        }
    }
}
