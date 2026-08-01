using System;
using Volo.Abp.Domain.Entities.Auditing;

namespace Restaurant.Order.Entities
{
    /// <summary>
    /// Şube + gün bazlı sipariş numarası sayacı. Bir (OrganizationUnitId, SequenceDate) çifti için
    /// tek satır olur (bkz. OrderDbContextModelCreatingExtensions'daki unique index). Sıradaki
    /// numara isteği eşzamanlı geldiğinde OrderManager, AggregateRoot'un otomatik ConcurrencyStamp'ı
    /// üzerinden optimistic concurrency ile çakışmayı yakalayıp yeniden dener (bkz. InventoryManager
    /// ile aynı desen).
    /// </summary>
    public class OrderSequence : CreationAuditedAggregateRoot<Guid>
    {
        public Guid OrganizationUnitId { get; private set; }

        /// <summary>
        /// Saat bileşeni olmadan, günün başlangıcına normalize edilmiş tarih.
        /// </summary>
        public DateTime SequenceDate { get; private set; }

        public int LastNumber { get; private set; }

        protected OrderSequence() { }

        public OrderSequence(Guid id, Guid organizationUnitId, DateTime sequenceDate) : base(id)
        {
            OrganizationUnitId = organizationUnitId;
            SequenceDate = sequenceDate.Date;
            LastNumber = 1;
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
