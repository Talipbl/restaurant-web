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

        /// <summary>
        /// Allergen bilgisi (bkz. AllergenType enum). AYNI çift anlamlı desende, "per base unit" (UnitCost ile aynı konvansiyon).
        /// </summary>
        public AllergenType AllergenTags { get; private set; }

        /// <summary>bkz. AllergenTags - nutrisyon alanları da AYNI çift anlamlı desende, "per base unit" (UnitCost ile aynı konvansiyon).</summary>
        public decimal? CaloriesPerBaseUnit { get; private set; }
        public decimal? ProteinPerBaseUnit { get; private set; }
        public decimal? FatPerBaseUnit { get; private set; }
        public decimal? CarbsPerBaseUnit { get; private set; }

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

        /// <summary>
        /// Satışın stok tüketim hesabını etkileyen son değişikliğin zamanı (birim dönüşümü eklendi,
        /// silindi ya da katsayısı değişti). Boşsa tanım oluşturulduğundan beri değişmemiştir.
        /// <para>
        /// Replay koruması (<c>ReplayCatalogGuard</c>) buna bakar, <c>LastModificationTime</c>'a değil:
        /// ABP stok kartı her değiştiğinde bağlı tanımın değişiklik zamanını da ilerletir; her satış
        /// "merkezde tanım değişti" görünür ve şubenin sonraki siparişi kalıcı reddedilirdi
        /// (<c>docs/pitfalls.md</c> → "ABP çatısı"). Ad, açıklama, alerjen gibi hesabı etkilemeyen değişiklikler bunu
        /// ilerletmez.
        /// </para>
        /// </summary>
        public DateTime? ConsumptionChangedAt { get; private set; }

        /// <summary>
        /// Mevcut bir tanımın tüketim hesabını etkileyen bir değişikliğini kaydeder. Zamanı çağıran verir
        /// (varlık saate bağımlı olamaz).
        /// </summary>
        public void MarkConsumptionChanged(DateTime changedAt)
        {
            ConsumptionChangedAt = changedAt;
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

        public void SetAllergenInfo(
            AllergenType allergenTags,
            decimal? caloriesPerBaseUnit,
            decimal? proteinPerBaseUnit,
            decimal? fatPerBaseUnit,
            decimal? carbsPerBaseUnit)
        {
            AllergenTags = allergenTags;
            CaloriesPerBaseUnit = caloriesPerBaseUnit;
            ProteinPerBaseUnit = proteinPerBaseUnit;
            FatPerBaseUnit = fatPerBaseUnit;
            CarbsPerBaseUnit = carbsPerBaseUnit;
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
                throw new BusinessException(InventoryErrorCodes.ConversionUnitSameAsBaseUnit)
                    .WithData("UnitCode", alternativeUnit.Code);
            }

            var existing = UnitConversions.FirstOrDefault(x => x.AlternativeUnit.Code == alternativeUnit.Code);
            if (existing != null)
            {
                throw new BusinessException(InventoryErrorCodes.UnitConversionAlreadyExists)
                    .WithData("UnitCode", alternativeUnit.Code)
                    .WithData("IngredientName", Name);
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
                throw new BusinessException(InventoryErrorCodes.ConversionFactorRequired)
                    .WithData("UnitCode", alternativeUnit.Code)
                    .WithData("BaseUnitCode", BaseUnit.Code);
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
                throw new BusinessException(InventoryErrorCodes.UnitConversionNotFound)
                    .WithData("UnitCode", unitCode)
                    .WithData("IngredientName", Name);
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
                throw new BusinessException(InventoryErrorCodes.UnitConversionNotFound)
                    .WithData("UnitCode", targetUnitCode)
                    .WithData("IngredientName", Name);
            }

            return baseQuantity / conversion.ConversionFactor;
        }

        /// <summary>
        /// Verilen birim başına fiyatı base unit başına fiyata çevirir. Örn.
        /// "koli" başına 250 TL, 1 koli = 25 kg ise -> 10 TL/kg. ConvertToBaseUnit(quantity, ...)
        /// ile SİMETRİKTİR: miktar çarpılırken fiyat bölünür, çünkü fiyat miktarın tersi yönde
        /// ölçeklenir (aynı toplam tutarı ifade eder: quantity * unitCost değişmez).
        /// </summary>
        public decimal ConvertUnitCostToBaseUnit(decimal costPerUnit, string unitCode)
        {
            if (unitCode == BaseUnit.Code)
                return costPerUnit;

            var baseUnitsPerUnit = ConvertToBaseUnit(1, unitCode);
            return costPerUnit / baseUnitsPerUnit;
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
