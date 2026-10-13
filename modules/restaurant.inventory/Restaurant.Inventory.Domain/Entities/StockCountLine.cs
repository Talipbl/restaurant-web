using System;
using Microsoft.EntityFrameworkCore;
using Volo.Abp;

namespace Restaurant.Inventory.Entities
{
    /// <summary>
    /// Bir <see cref="StockCountSession"/>'in owned satırları. Belge oluşturulduktan sonra değiştirilebilir.
    /// Fiili sayım miktarı (ActualQuantity) null geçilirse satır "sayılmadı" durumuna geri döner (düzeltme senaryosu).
    /// </summary>
    [Owned]
    public class StockCountLine
    {
        public int Id { get; private set; }

        /// <summary>
        /// Satırın her veritabanında aynı kalan kimliği. <see cref="Id"/> her veritabanında ayrı
        /// üretilir; kutuda yazılan satır bulutta bu anahtarla bulunur. Satır oluşturulurken bir kez
        /// üretilir ve değişmez.
        /// </summary>
        public Guid LineKey { get; private set; }

        /// <summary>Şubeye özel stok kaydı (bkz. Ingredient) - IngredientDefinition DEĞİL.</summary>
        public Guid IngredientId { get; private set; }

        /// <summary>T0'da seed edilir, ilk (ve her sonraki) SetActualQuantity cagrısında CountedAt anındaki değere yeniden damgalanır.</summary>
        public decimal TheoreticalQuantity { get; private set; }

        /// <summary>Fiili sayım miktarı (base unit). Null = sayılmadı.</summary>
        public decimal? ActualQuantity { get; private set; }

        /// <summary>Bu satırın fiilen SAYILDIĞI an. Null = hiç sayılmadı/geri alındı.</summary>
        public DateTime? CountedAt { get; private set; }

        /// <summary>Oturum açılışında dondurulmuş birim maliyet (base unit başına) - bkz. sınıf XML doc'u.</summary>
        public decimal UnitCostAtSnapshot { get; private set; }

        /// <summary>ActualQuantity - TheoreticalQuantity. Sayılmamış satır için null.</summary>
        public decimal? DifferenceQuantity => ActualQuantity.HasValue ? ActualQuantity.Value - TheoreticalQuantity : null;

        /// <summary>
        /// DifferenceQuantity * UnitCostAtSnapshot, 2 ondalığa yuvarlanmış. Sayılmamış satır için null.
        /// </summary>
        public decimal? DifferenceAmount => DifferenceQuantity.HasValue
            ? Math.Round(DifferenceQuantity.Value * UnitCostAtSnapshot, 2, MidpointRounding.AwayFromZero)
            : null;

        public bool IsCounted => ActualQuantity.HasValue;

        private StockCountLine() { }

        internal StockCountLine(Guid ingredientId, decimal theoreticalQuantity, decimal unitCostAtSnapshot)
        {
            LineKey = Guid.NewGuid();
            IngredientId = ingredientId;
            TheoreticalQuantity = theoreticalQuantity;
            UnitCostAtSnapshot = unitCostAtSnapshot;
            ActualQuantity = null;
        }

        /// <summary>
        /// Fiili miktarı ayarlar. null geçilmesi satırı "sayılmadı" durumuna geri döndürür (düzeltme senaryosu).
        /// actualQuantity dolu geçildiğinde, TheoreticalQuantity yeniden damgalanır ve CountedAt ayarlanır.
        /// </summary>
        internal void SetActualQuantity(decimal? actualQuantity, decimal? theoreticalQuantityAtCountTime, DateTime countedAt)
        {
            if (actualQuantity.HasValue && actualQuantity.Value < 0)
            {
                throw new BusinessException(InventoryErrorCodes.StockCountActualQuantityCannotBeNegative)
                    .WithData("ActualQuantity", actualQuantity.Value);
            }

            ActualQuantity = actualQuantity;

            if (actualQuantity.HasValue)
            {
                TheoreticalQuantity = theoreticalQuantityAtCountTime!.Value;
                CountedAt = countedAt;
            }
            else
            {
                CountedAt = null;
            }
        }
    }
}
