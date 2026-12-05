using System;
using System.Collections.Generic;
using Microsoft.EntityFrameworkCore;
using Volo.Abp.Domain.Values;

namespace Restaurant.Order.Entities
{
    /// <summary>
    /// Sipariş satırında seçilen modifiye. Ad ve ek ücret, satırın eklendiği andaki opsiyondan
    /// kopyalanır ve bir daha değişmez: opsiyon sonradan silinse de geçmiş satır aynı kalır.
    /// <para>
    /// <b>Value object:</b> kimliği yoktur, veritabanı da kimlik üretmez. Geçmiş kutuya aktarılırken
    /// satır kimlikleri IDENTITY_INSERT ile korunur ve SQL Server bunu bir oturumda yalnız tek tabloda açabilir.
    /// </para>
    /// <para>
    /// Anahtar OrderLineId + Position'dır. Position seçimlerin giriliş sırasıdır (fiş ve mutfak
    /// çıktısı bu sırayı izler) ve eşitliğe dahildir; dahil olmasaydı EF aynı değerdeki ikinci
    /// seçimi yüklerken düşürebilirdi.
    /// </para>
    /// </summary>
    [Owned]
    public class OrderLineModifierSelection : ValueObject
    {
        /// <summary>Satır içindeki sıra (0'dan başlar); yalnız <see cref="OrderLine"/> atar.</summary>
        public int Position { get; private set; }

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

        /// <summary>
        /// Satırdaki yerini taşıyan YENİ bir örnek döner; value object değiştirilmez.
        /// </summary>
        internal OrderLineModifierSelection AtPosition(int position)
        {
            return new OrderLineModifierSelection(ModifierGroupId, ModifierOptionId, Name, ExtraCharge)
            {
                Position = position
            };
        }

        protected override IEnumerable<object> GetAtomicValues()
        {
            yield return Position;
            yield return ModifierGroupId;
            yield return ModifierOptionId;
            yield return Name;
            yield return ExtraCharge;
        }
    }
}
