using System;
using System.Collections.Generic;
using Microsoft.EntityFrameworkCore;
using Volo.Abp.Domain.Values;

namespace Restaurant.Order.Entities
{
    /// <summary>
    /// bkz. REST-183 - bir sipariş satırında seçilen modifiye. Name/ExtraCharge, satır eklenirken
    /// (bkz. OrderManager.AddLineAsync) o anki ModifierOption değerlerinden DONDURULUR -
    /// UnitPrice/UnitCost/TaxRate ile AYNI "freeze-at-add-time" gerekçesi (REST-99): grup/opsiyon
    /// sonradan yeniden adlandırılsa/silinse bile geçmiş sipariş satırı değişmez.
    ///
    /// <para>
    /// bkz. REST-319 - <b>value object</b>. Satırın aksine kimliği ve yaşam döngüsü yoktur:
    /// yalnız satır oluşturulurken yaratılır, sonra hiç değişmez ve kimliğine dışarıdan hiçbir
    /// yer başvurmaz (REST-299'un eşlemesi yalnız SATIR kimliğini taşır). Eskiden taşıdığı
    /// <c>int Id</c> veritabanının ürettiği teknik bir identity'ydi; ikinci bir identity tablosu,
    /// kutuya geçmişi aktarırken satır kimliklerini korumayı imkânsız kılıyordu - SQL Server bir
    /// oturumda aynı anda yalnız BİR tabloda IDENTITY_INSERT açık tutabiliyor.
    /// </para>
    ///
    /// <para>
    /// <see cref="Position"/> satır içindeki sıradır ve depolama anahtarının parçasıdır
    /// (<c>OrderLineId + Position</c>). <b>Eşitliğe dâhildir</b>, bilerek: iki kopya değer olarak
    /// eşit sayılsaydı EF, sorgudan koleksiyonu doldururken ikincisini "zaten var" diye listeye
    /// eklemeyebilir, seçim yüklemede sessizce kaybolurdu. Kopya seçim ARTIK ÜRETİLMİYOR
    /// (OrderManager.ResolveModifierSelectionsAsync reddediyor) ve mevcut veride de kopya
    /// olmadığı sorguyla doğrulandı; yine de anahtar doğal anahtara (OrderLineId, ModifierOptionId)
    /// ÇEVRİLMİYOR: Position satır içindeki SIRA bilgisini taşıyor (fiş/mutfak yazdırmada seçimlerin
    /// girildiği sırayla görünmesi buna bağlı) ve doğal anahtar bu bilgiyi yok ederdi.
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
