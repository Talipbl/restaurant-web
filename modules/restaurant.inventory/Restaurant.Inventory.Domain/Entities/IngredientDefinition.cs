using System;
using System.Collections.Generic;
using System.Linq;
using Volo.Abp;
using Volo.Abp.Domain.Entities.Auditing;
using Volo.Abp.MultiTenancy;

namespace Restaurant.Inventory.Entities
{
    /// <summary>
    /// Bir malzemenin tenant geneli tanımı (isim, kod, temel birim, birim dönüşümleri).
    /// Şubeye özel stok/maliyet bilgisi <see cref="Ingredient"/> üzerinde tutulur; bir tanımın
    /// her şubede bir <see cref="Ingredient"/> (stok) kaydı olabilir.
    /// </summary>
    public class IngredientDefinition : FullAuditedAggregateRoot<Guid>, IMultiTenant
    {
        public string Name { get; private set; }
        public string Code { get; private set; }
        public string? Description { get; private set; }

        // Temel birim - tüm stok bu birimde tutulur
        public UnitOfMeasure BaseUnit { get; private set; }

        // Alternatif birimler ve dönüşüm oranları
        public ICollection<IngredientUnitConversion> UnitConversions { get; private set; }

        public Guid? TenantId { get; set; }

        protected IngredientDefinition()
        {
            UnitConversions = new List<IngredientUnitConversion>();
        }

        public IngredientDefinition(
            Guid id,
            string name,
            string code,
            UnitOfMeasure baseUnit
        ) : base(id)
        {
            SetName(name);
            SetCode(code);

            BaseUnit = baseUnit;

            UnitConversions = new List<IngredientUnitConversion>();
        }

        public void SetName(string name)
        {
            Name = Check.NotNullOrWhiteSpace(name, nameof(name), IngredientConsts.MaxNameLength);
        }

        public void SetCode(string code)
        {
            Code = Check.NotNullOrWhiteSpace(code, nameof(code), IngredientConsts.MaxCodeLength);
        }

        public void SetDescription(string? description)
        {
            Description = description;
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
    }
}
