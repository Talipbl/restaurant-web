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

        // Tedarik
        public Guid? PreferredSupplierId { get; private set; }
        public int? LeadTimeDays { get; private set; }

        public bool IsActive { get; private set; }

        // Navigation properties
        //public virtual Supplier? PreferredSupplier { get; private set; }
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

        /// <summary>
        /// Alternatif birim tanımlama (örn: kg -> gr dönüşümü)
        /// </summary>
        public void AddUnitConversion(UnitOfMeasure alternativeUnit, decimal conversionFactor, bool isForPurchase = false, bool isForRecipe = false)
        {
            // Zaten var mı kontrol et
            var existing = UnitConversions.FirstOrDefault(x => x.AlternativeUnit.Code == alternativeUnit.Code);
            if (existing != null)
            {
                throw new InvalidOperationException($"Unit conversion for {alternativeUnit.Code} already exists");
            }

            UnitConversions.Add(new IngredientUnitConversion(
                alternativeUnit,
                conversionFactor,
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

            var conversion = UnitConversions.FirstOrDefault(x => x.AlternativeUnit.Code == targetUnitCode);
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

    public class Supplier : FullAuditedAggregateRoot<Guid>, IMultiTenant
    {
        /// <summary>
        /// Tedarikçi firma adı / ünvanı
        /// </summary>
        public string Title { get; private set; }

        /// <summary>
        /// Vergi No / TC Kimlik No
        /// </summary>
        public string VknTckn { get; private set; }

        /// <summary>
        /// Tedarikçi kodu
        /// Örn: SUP-001
        /// </summary>
        public string Code { get; private set; }

        /// <summary>
        /// Açıklama / not
        /// </summary>
        public string? Description { get; private set; }

        /// <summary>
        /// Aktif/Pasif durumu
        /// </summary>
        public bool IsActive { get; private set; }

        // Multi Tenant
        public Guid? TenantId { get; set; }

        // Navigation Property
        public virtual ICollection<Ingredient> Ingredients { get; private set; }

        protected Supplier()
        {
            Ingredients = new List<Ingredient>();
        }

        public Supplier(
            Guid id,
            string title,
            string vknTckn,
            string code
        ) : base(id)
        {
            SetTitle(title);
            SetVknTckn(vknTckn);
            SetCode(code);

            IsActive = true;

            Ingredients = new List<Ingredient>();
        }

        public void SetTitle(string title)
        {
            Title = Check.NotNullOrWhiteSpace(
                title,
                nameof(title),
                SupplierConsts.MaxTitleLength
            );
        }

        public void SetVknTckn(string vknTckn)
        {
            vknTckn = Check.NotNullOrWhiteSpace(
                vknTckn,
                nameof(vknTckn),
                SupplierConsts.VknTcknLength
            );

            // Basit doğrulama
            if (vknTckn.Length != 10 && vknTckn.Length != 11)
            {
                throw new ArgumentException(
                    "VKN must be 10 digits or TCKN must be 11 digits"
                );
            }

            if (!vknTckn.All(char.IsDigit))
            {
                throw new ArgumentException(
                    "VKN/TCKN must contain only numeric characters"
                );
            }

            VknTckn = vknTckn;
        }

        public void SetCode(string code)
        {
            Code = Check.NotNullOrWhiteSpace(
                code,
                nameof(code),
                SupplierConsts.MaxCodeLength
            );
        }

        public void SetDescription(string? description)
        {
            Description = description;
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
