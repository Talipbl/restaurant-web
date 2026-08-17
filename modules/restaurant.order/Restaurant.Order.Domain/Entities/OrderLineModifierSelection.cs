using System;
using Microsoft.EntityFrameworkCore;

namespace Restaurant.Order.Entities
{
    /// <summary>
    /// bkz. REST-183 - OrderLine'ın owned koleksiyonu (Payment/OrderLine'ın kendisiyle AYNI desen -
    /// kendi başına repository'si yok, yaşam döngüsü OrderLine'a bağlı). Name/ExtraCharge, satır
    /// eklenirken (bkz. OrderManager.AddLineAsync) o anki ModifierOption değerlerinden DONDURULUR -
    /// UnitPrice/UnitCost/TaxRate ile AYNI "freeze-at-add-time" gerekçesi (REST-99): grup/opsiyon
    /// sonradan yeniden adlandırılsa/silinse bile geçmiş sipariş satırı değişmez.
    /// </summary>
    [Owned]
    public class OrderLineModifierSelection
    {
        public int Id { get; private set; }

        public Guid ModifierGroupId { get; private set; }

        public Guid ModifierOptionId { get; private set; }

        public string Name { get; private set; }

        /// <summary>Donuk, adet başına ek ücret (bkz. OrderLine.ModifierChargeAmount - bu satırların toplamı).</summary>
        public decimal ExtraCharge { get; private set; }

        private OrderLineModifierSelection() { }

        internal OrderLineModifierSelection(Guid modifierGroupId, Guid modifierOptionId, string name, decimal extraCharge)
        {
            ModifierGroupId = modifierGroupId;
            ModifierOptionId = modifierOptionId;
            Name = name;
            ExtraCharge = extraCharge;
        }
    }
}
