using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Volo.Abp;
using Volo.Abp.Domain.Entities.Auditing;

namespace Restaurant.Inventory.Entities
{
    public class Ingredient : FullAuditedAggregateRoot<Guid>
    {
        public string Name { get; private set; }
        public string Code { get; private set; }
        public string? Description { get; private set; }

        // Temel birim - tüm stok bu birimde tutulur
        public UnitOfMeasure BaseUnit { get; private set; }

        // Alternatif birimler ve dönüşüm oranları
        private readonly List<IngredientUnitConversion> _unitConversions;
        public IReadOnlyList<IngredientUnitConversion> UnitConversions => _unitConversions.AsReadOnly();

        // Stok seviyeleri (BaseUnit cinsinden)
        public decimal CurrentStock { get; private set; }
        public decimal ReorderPoint { get; private set; }
        public decimal? TargetStockLevel { get; private set; }

        // Maliyet (BaseUnit başına)
        public decimal UnitCost { get; private set; }
        public string Currency { get; private set; }

        // Tedarik
        public Guid? PreferredSupplierId { get; private set; }
        public int? LeadTimeDays { get; private set; }

        public bool IsActive { get; private set; }

        // Navigation properties
        //public virtual Supplier? PreferredSupplier { get; private set; }
        public virtual ICollection<StockTransaction> StockTransactions { get; private set; }

        private Ingredient()
        {
            _unitConversions = new List<IngredientUnitConversion>();
        }

        public Ingredient(
            Guid id,
            string name,
            string code,
            UnitOfMeasure baseUnit,
            decimal unitCost,
            string currency = "TRY"
        ) : base(id)
        {
            SetName(name);
            SetCode(code);
            BaseUnit = baseUnit;
            SetUnitCost(unitCost, currency);
            CurrentStock = 0;
            ReorderPoint = 0;
            IsActive = true;
            _unitConversions = new List<IngredientUnitConversion>();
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

        /// <summary>
        /// Alternatif birim tanımlama (örn: kg -> gr dönüşümü)
        /// </summary>
        public void AddUnitConversion(UnitOfMeasure alternativeUnit, decimal conversionFactor, bool isForPurchase = false, bool isForRecipe = false)
        {
            // Zaten var mı kontrol et
            var existing = _unitConversions.FirstOrDefault(x => x.AlternativeUnit.Code == alternativeUnit.Code);
            if (existing != null)
            {
                throw new InvalidOperationException($"Unit conversion for {alternativeUnit.Code} already exists");
            }

            _unitConversions.Add(new IngredientUnitConversion(
                alternativeUnit,
                conversionFactor,
                isForPurchase,
                isForRecipe
            ));
        }

        public void RemoveUnitConversion(string unitCode)
        {
            var conversion = _unitConversions.FirstOrDefault(x => x.AlternativeUnit.Code == unitCode);
            if (conversion != null)
            {
                _unitConversions.Remove(conversion);
            }
        }

        /// <summary>
        /// Verilen miktarı base unit'e dönüştür
        /// </summary>
        public decimal ConvertToBaseUnit(decimal quantity, string unitCode)
        {
            if (unitCode == BaseUnit.Code)
                return quantity;

            var conversion = _unitConversions.FirstOrDefault(x => x.AlternativeUnit.Code == unitCode);
            if (conversion == null)
            {
                throw new InvalidOperationException($"No conversion found for unit: {unitCode}");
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

            var conversion = _unitConversions.FirstOrDefault(x => x.AlternativeUnit.Code == targetUnitCode);
            if (conversion == null)
            {
                throw new InvalidOperationException($"No conversion found for unit: {targetUnitCode}");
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

            foreach (var conversion in _unitConversions.Where(x => x.IsForPurchase))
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

            foreach (var conversion in _unitConversions.Where(x => x.IsForRecipe))
            {
                yield return conversion.AlternativeUnit;
            }
        }
    }
}
