using System;
using Microsoft.EntityFrameworkCore;
using Volo.Abp;

namespace Restaurant.Inventory.Entities
{
    /// <summary>
    /// StockCount'ın owned koleksiyonu (bkz. PurchaseOrderLine - aynı desen).
    ///
    /// bkz. REST-212 - TheoreticalQuantity ARTIK oturum açılışında (T0) DEĞİL, bu satırın fiili
    /// miktarının GİRİLDİĞİ ANDA (Tc) dondurulur (bkz. SetActualQuantity). Kısmi sayımda şube
    /// donmadığından (REST-208) T0→Tc arasında hareket olabilir; delta kuralı bu hareketleri ancak
    /// teorik değer Tc'yi temsil ediyorsa doğru absorbe eder - aksi halde T0→Tc arası hareket sayım
    /// sonucuna İKİNCİ KEZ karışır (bkz. REST-212 ticket'ındaki ispat). Tam sayımda şube donuk
    /// olduğundan T0=Tc - bu değişiklik orada gözlemlenebilir bir fark yaratmaz.
    /// UnitCostAtSnapshot BİLİNÇLİ OLARAK hâlâ T0'da donuyor (bkz. Start()) - bu REST-166'nın ayrı,
    /// deliberate kararı (onay anındaki güncel maliyetin geçmiş sayımı etkilememesi), REST-212
    /// yalnızca teorik MİKTARI hedefliyor.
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

        /// <summary>bkz. REST-212 - T0'da seed edilir, ilk (ve her sonraki) SetActualQuantity çağrısında CountedAt anındaki değere yeniden damgalanır.</summary>
        public decimal TheoreticalQuantity { get; private set; }

        /// <summary>Fiili sayım miktarı (base unit). Null = sayılmadı.</summary>
        public decimal? ActualQuantity { get; private set; }

        /// <summary>bkz. REST-212 - bu satırın fiilen SAYILDIĞI an. Null = hiç sayılmadı/geri alındı.</summary>
        public DateTime? CountedAt { get; private set; }

        /// <summary>Oturum açılışında dondurulmuş birim maliyet (base unit başına) - bkz. sınıf XML doc'u, REST-212'de değişmedi.</summary>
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
        /// (düzeltme senaryosu) - bu durumda CountedAt de temizlenir, TheoreticalQuantity dokunulmaz
        /// (Approve zaten yalnızca IsCounted satırları işler, kullanılmayacaktır).
        ///
        /// bkz. REST-212 - actualQuantity dolu geçildiğinde (ilk sayım VEYA düzeltme), TheoreticalQuantity
        /// theoreticalQuantityAtCountTime ile YENİDEN damgalanır ve CountedAt bu ana (countedAt) ayarlanır.
        /// theoreticalQuantityAtCountTime, çağıran taraf (StockCount → AppService) tarafından bu ÇAĞRI
        /// ANINDA Ingredient'ten TAZE okunmuş olmalı - satır kendi başına başka bir aggregate'e erişmez.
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
