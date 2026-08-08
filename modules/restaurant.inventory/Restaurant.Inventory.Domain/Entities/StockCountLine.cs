using System;
using Microsoft.EntityFrameworkCore;
using Volo.Abp;

namespace Restaurant.Inventory.Entities
{
    /// <summary>
    /// StockCount'ın owned koleksiyonu (bkz. PurchaseOrderLine - aynı desen). TheoreticalQuantity
    /// ve UnitCostAtSnapshot, oturum açılışında DONDURULUR ve bir daha değişmez (bkz. REST-165).
    ///
    /// ActualQuantity BİLEREK nullable: null = "bu satır henüz sayılmadı", 0 = "sayıldı ve fiilen
    /// sıfır bulundu" (bkz. REST-164 - ProductOrganizationUnit.Cost ile aynı null/sıfır ayrımı).
    /// Bu ayrım olmadan girilmemiş bir satır tüm teorik stoğu "kayıp" olarak raporlar.
    /// </summary>
    [Owned]
    public class StockCountLine
    {
        public int Id { get; private set; }

        /// <summary>Şubeye özel stok kaydı (bkz. Ingredient) - IngredientDefinition DEĞİL.</summary>
        public Guid IngredientId { get; private set; }

        /// <summary>Oturum açılışında dondurulmuş teorik stok (base unit).</summary>
        public decimal TheoreticalQuantity { get; private set; }

        /// <summary>Fiili sayım miktarı (base unit). Null = sayılmadı.</summary>
        public decimal? ActualQuantity { get; private set; }

        /// <summary>Oturum açılışında dondurulmuş birim maliyet (base unit başına).</summary>
        public decimal UnitCostAtSnapshot { get; private set; }

        /// <summary>ActualQuantity - TheoreticalQuantity. Sayılmamış satır için null.</summary>
        public decimal? DifferenceQuantity => ActualQuantity.HasValue ? ActualQuantity.Value - TheoreticalQuantity : null;

        /// <summary>
        /// DifferenceQuantity * UnitCostAtSnapshot (bkz. REST-166 - onay anındaki GÜNCEL maliyet
        /// değil, dondurulmuş maliyet kullanılır; aksi halde arada gelen bir alış geçmiş sayımın
        /// fark tutarını değiştirirdi).
        /// </summary>
        public decimal? DifferenceAmount => DifferenceQuantity.HasValue
            ? Math.Round(DifferenceQuantity.Value * UnitCostAtSnapshot, 2, MidpointRounding.AwayFromZero)
            : null;

        public bool IsCounted => ActualQuantity.HasValue;

        private StockCountLine() { }

        internal StockCountLine(Guid ingredientId, decimal theoreticalQuantity, decimal unitCostAtSnapshot)
        {
            IngredientId = ingredientId;
            TheoreticalQuantity = theoreticalQuantity;
            UnitCostAtSnapshot = unitCostAtSnapshot;
            ActualQuantity = null;
        }

        /// <summary>
        /// Fiili miktarı ayarlar. null geçilmesi satırı bilerek "sayılmadı" durumuna geri döndürür
        /// (düzeltme senaryosu).
        /// </summary>
        internal void SetActualQuantity(decimal? actualQuantity)
        {
            if (actualQuantity.HasValue && actualQuantity.Value < 0)
            {
                throw new BusinessException(InventoryErrorCodes.StockCountActualQuantityCannotBeNegative)
                    .WithData("ActualQuantity", actualQuantity.Value);
            }

            ActualQuantity = actualQuantity;
        }
    }
}
