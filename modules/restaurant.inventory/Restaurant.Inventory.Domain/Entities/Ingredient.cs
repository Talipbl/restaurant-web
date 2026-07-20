using Restaurant.Shared.Organizations;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Volo.Abp;
using Volo.Abp.Domain.Entities.Auditing;
using Volo.Abp.MultiTenancy;

namespace Restaurant.Inventory.Entities
{
    public class Ingredient : FullAuditedAggregateRoot<Guid>, IMultiTenant, IMultiOrganizationUnit
    {
        public string Name { get; private set; }
        public string Code { get; private set; }
        public string? Description { get; private set; }

        // Temel birim - tüm stok bu birimde tutulur
        public UnitOfMeasure BaseUnit { get; private set; }

        // Alternatif birimler ve dönüşüm oranları
        public ICollection<IngredientUnitConversion> UnitConversions { get; private set; }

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
            UnitConversions = new List<IngredientUnitConversion>();
            StockTransactions = new List<StockTransaction>();
        }

        public Ingredient(
            Guid id,
            string name,
            string code,
            UnitOfMeasure baseUnit,
            decimal unitCost,
            string currency = "TRY",
            decimal wasteRate = 0
        ) : base(id)
                {
            SetName(name);
            SetCode(code);

            BaseUnit = baseUnit;

            SetUnitCost(unitCost, currency);
            SetWasteRate(wasteRate);

            CurrentStock = 0;
            ReorderPoint = 0;
            IsActive = true;

            UnitConversions = new List<IngredientUnitConversion>();
            StockTransactions = new List<StockTransaction>();
        }

        public void SetName(string name)
        {
            Name = Check.NotNullOrWhiteSpace(name, nameof(name), IngredientConsts.MaxNameLength);
        }

        public void SetCode(string code)
        {
            Code = Check.NotNullOrWhiteSpace(code, nameof(code), IngredientConsts.MaxCodeLength);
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
            if (wasteRate < 0)
            {
                throw new BusinessException(
                    code: InventoryErrorCodes.InvalidWasteRate,
                    message: "Waste rate cannot be negative"
                );
            }

            if (wasteRate >= 100)
            {
                throw new BusinessException(
                    code: InventoryErrorCodes.InvalidWasteRate,
                    message: "Waste rate cannot be greater than or equal to 100"
                );
            }

            WasteRate = wasteRate;
        }

        /// <summary>
        /// Alternatif birim tanımlama (örn: kg -> gr dönüşümü).
        /// Aynı UnitType içindeki standart metrik birimler (kg/g, lt/ml) arası dönüşüm fiziksel
        /// bir sabit olduğundan otomatik hesaplanır; conversionFactor bu durumda opsiyoneldir ve
        /// verilse dahi doğru sabit ile değiştirilir. Farklı ölçü tipleri (örn. pcs -> kg) ise
        /// ingredient'e özgüdür (adet ağırlığı, yoğunluk vb.) ve manuel conversionFactor gerektirir.
        /// </summary>
        public void AddUnitConversion(UnitOfMeasure alternativeUnit, decimal? conversionFactor = null, bool isForPurchase = false, bool isForRecipe = false)
        {
            if (alternativeUnit.Code == BaseUnit.Code)
            {
                throw new BusinessException(
                    code: InventoryErrorCodes.ConversionUnitSameAsBaseUnit,
                    message: $"'{alternativeUnit.Code}' is already the base unit of this ingredient; it cannot be added as an alternative unit conversion"
                );
            }

            // Zaten var mı kontrol et
            var existing = UnitConversions.FirstOrDefault(x => x.AlternativeUnit.Code == alternativeUnit.Code);
            if (existing != null)
            {
                throw new BusinessException(
                    code: InventoryErrorCodes.UnitConversionAlreadyExists,
                    message: $"Unit conversion for '{alternativeUnit.Code}' already exists on ingredient '{Name}'"
                );
            }

            decimal factor;
            if (StandardMetricUnits.TryGetConversionFactor(alternativeUnit, BaseUnit, out var standardFactor))
            {
                factor = standardFactor;
            }
            else if (conversionFactor.HasValue)
            {
                factor = conversionFactor.Value;
            }
            else
            {
                throw new BusinessException(
                    code: InventoryErrorCodes.ConversionFactorRequired,
                    message: $"'{alternativeUnit.Code}' -> '{BaseUnit.Code}' dönüşümü otomatik hesaplanamıyor " +
                             "(farklı ölçü tipi). Lütfen ConversionFactor değerini elle girin."
                );
            }

            UnitConversions.Add(new IngredientUnitConversion(
                alternativeUnit,
                factor,
                isForPurchase,
                isForRecipe
            ));
        }

        public void RemoveUnitConversion(string unitCode)
        {
            var conversion = UnitConversions.FirstOrDefault(x => x.AlternativeUnit.Code == unitCode);
            if (conversion != null)
            {
                UnitConversions.Remove(conversion);
            }
        }

        /// <summary>
        /// Verilen miktarı base unit'e dönüştür
        /// </summary>
        public decimal ConvertToBaseUnit(decimal quantity, string unitCode)
        {
            if (unitCode == BaseUnit.Code)
                return quantity;

            var conversion = UnitConversions.FirstOrDefault(x => x.AlternativeUnit.Code == unitCode);
            if (conversion == null)
            {
                throw new BusinessException(
                    code: InventoryErrorCodes.UnitConversionNotFound,
                    message: $"No conversion found for unit '{unitCode}' on ingredient '{Name}'"
                );
            }

            return quantity * conversion.ConversionFactor;
        }

        /// <summary>
        /// Base unit'ten başka birime dönüştür
        /// </summary>
        public decimal ConvertFromBaseUnit(decimal baseQuantity, string targetUnitCode)
        {
            if (targetUnitCode == BaseUnit.Code)
                return baseQuantity;

            var conversion = UnitConversions.FirstOrDefault(x => x.AlternativeUnit.Code == targetUnitCode);
            if (conversion == null)
            {
                throw new BusinessException(
                    code: InventoryErrorCodes.UnitConversionNotFound,
                    message: $"No conversion found for unit '{targetUnitCode}' on ingredient '{Name}'"
                );
            }

            return baseQuantity / conversion.ConversionFactor;
        }

        /// <summary>
        /// Stok düzeltme (BaseUnit cinsinden)
        /// </summary>
        public void AdjustStock(decimal quantityInBaseUnit, string reason)
        {
            var previousStock = CurrentStock;
            CurrentStock += quantityInBaseUnit;

            if (CurrentStock < 0)
            {
                throw new InvalidOperationException($"Stock cannot be negative. Current: {previousStock}, Adjustment: {quantityInBaseUnit}");
            }

            // Domain event
            //AddDistributedEvent(new IngredientStockAdjustedEto
            //{
            //    IngredientId = Id,
            //    PreviousStock = previousStock,
            //    AdjustmentQuantity = quantityInBaseUnit,
            //    NewStockLevel = CurrentStock,
            //    Reason = reason,
            //    Unit = BaseUnit.Code
            //});
        }

        /// <summary>
        /// Farklı birimde stok düzeltme
        /// </summary>
        public void AdjustStockInUnit(decimal quantity, string unitCode, string reason)
        {
            var quantityInBase = ConvertToBaseUnit(quantity, unitCode);
            AdjustStock(quantityInBase, reason);
        }

        public bool IsBelowReorderPoint()
        {
            return CurrentStock <= ReorderPoint;
        }

        public decimal CalculateTotalValue()
        {
            return CurrentStock * UnitCost;
        }

        /// <summary>
        /// Alış için kullanılabilir birimleri getir
        /// </summary>
        public IEnumerable<UnitOfMeasure> GetPurchaseUnits()
        {
            yield return BaseUnit;

            foreach (var conversion in UnitConversions.Where(x => x.IsForPurchase))
            {
                yield return conversion.AlternativeUnit;
            }
        }

        /// <summary>
        /// Reçete için kullanılabilir birimleri getir
        /// </summary>
        public IEnumerable<UnitOfMeasure> GetRecipeUnits()
        {
            yield return BaseUnit;

            foreach (var conversion in UnitConversions.Where(x => x.IsForRecipe))
            {
                yield return conversion.AlternativeUnit;
            }
        }

        public void SetDescription(string description)
        {
            Description = description;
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
