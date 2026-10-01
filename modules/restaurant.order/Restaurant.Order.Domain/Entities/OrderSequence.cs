using System;
using Volo.Abp.Domain.Entities.Auditing;

namespace Restaurant.Order.Entities
{
    /// <summary>
    /// bkz. REST-294 / REST-308 - şube + terminal + gün bazlı sipariş numarası sayacı.
    ///
    /// Bir (OrganizationUnitId, TerminalId, SequenceDate) üçlüsü için tek satır olur (bkz.
    /// OrderDbContextModelCreatingExtensions'daki unique index). Terminal başına ayrı sayaç
    /// tutulmasının sebebi offline çalışmadır: kutu, merkezî bir sayaca ulaşamadan numara
    /// üretebilmelidir ve iki terminal aynı anda numara üretirken çakışmamalıdır.
    ///
    /// <see cref="TerminalId"/> bulut tarafında <c>null</c>'dır — bulutta sipariş bir terminale
    /// bağlı değildir ve tek yazar zaten buluttur. Null'lar tek bir sayaç satırında toplanır.
    ///
    /// <b>Numara boşluksuzdur.</b> Sayaç artışı ile siparişin kaydı aynı Unit of Work içinde
    /// olur; sipariş kaydedilmezse sayaç da artmış olmaz.
    /// </summary>
    public class OrderSequence : CreationAuditedAggregateRoot<Guid>
    {
        public Guid OrganizationUnitId { get; private set; }

        /// <summary>Siparişi açan terminal; bulutta <c>null</c>.</summary>
        public Guid? TerminalId { get; private set; }

        /// <summary>
        /// Saat bileşeni olmadan, günün başlangıcına normalize edilmiş tarih.
        /// </summary>
        public DateTime SequenceDate { get; private set; }

        public int LastNumber { get; private set; }

        protected OrderSequence() { }

        public OrderSequence(Guid id, Guid organizationUnitId, Guid? terminalId, DateTime sequenceDate) : base(id)
        {
            OrganizationUnitId = organizationUnitId;
            TerminalId = terminalId;
            SequenceDate = sequenceDate.Date;

            // SIFIRDAN başlar: ilk GetNext() 1 döner. Önceki sürüm 1'den başlayıp GetNext()
            // içinde önce artırdığı için günün ilk siparişi 2 numarasını alıyordu (REST-308'in
            // yan bulgusu). Sayaç hiç kullanılmadığından veri düzeltmesi gerekmedi.
            LastNumber = 0;
        }

        /// <summary>
        /// Sayacı bir artırır ve yeni değeri döner.
        /// </summary>
        public int GetNext()
        {
            LastNumber++;
            return LastNumber;
        }
    }
}
