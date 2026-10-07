using System;
using Volo.Abp;
using Volo.Abp.Domain.Entities;
using Volo.Abp.MultiTenancy;

namespace Restaurant.Order.Entities
{
    /// <summary>
    /// Order aggregate'inin ÇOCUĞUDUR, kök değil: kök olsaydı iki eşzamanlı yazar Order.AddPayment'taki
    /// fazla ödeme kontrolünü aşabilirdi. Owned değil, kendi tablosu olan bir entity'dir, çünkü kasa
    /// oturumu, gün sonu ve bahşiş raporları Payment düzeyinde gruplar.
    ///
    /// Tek yazma yolu Order.AddPayment'tır: constructor internal'dır ve Application'dan derlenmez.
    /// Repository yalnız IReadOnlyRepository&lt;Payment, Guid&gt; olarak sunulur; IOrderDbContext'te
    /// DbSet&lt;Payment&gt; bilinçli olarak yoktur, yoksa ABP yazılabilir repository'yi de kaydederdi
    /// (bkz. OrderEntityFrameworkCoreModule).
    /// </summary>
    public class Payment : Entity<Guid>, IMultiTenant
    {
        public Guid? TenantId { get; private set; }

        public Guid OrderId { get; private set; }

        public PaymentType Type { get; private set; }

        public decimal Amount { get; private set; }

        /// <summary>
        /// Bahşiş - sipariş tutarına (TotalAmount) DAHİL DEĞİL, fazla ödeme kontrolünü
        /// (Order.AddPayment - Amount TotalAmount'ı aşamaz) bozmaz. Bahşiş raporunda ayrı raporlanır.
        /// </summary>
        public decimal Tip { get; private set; }

        public DateTime PaidAt { get; private set; }

        /// <summary>
        /// bkz. REST-217 - ödemeyi FİİLEN ALAN kullanıcı (garson açabilir, kasiyer tahsil edebilir -
        /// Order.CreatorId'den TÜRETİLEMEZ). Geçmiş ödemelerde null - "bilinmiyor" anlamına gelir,
        /// sahte bir değer (ör. Order.CreatorId) ATANMAZ (bkz. ProductOrganizationUnit.Cost null
        /// semantiğiyle AYNI gerekçe).
        /// </summary>
        public Guid? ReceivedByUserId { get; private set; }

        /// <summary>
        /// bkz. REST-216 - ödeme anında açık olan kasa oturumu. Yalnızca PaymentType.Cash için
        /// ZORUNLU (bkz. OrderAppService.AddPaymentAsync - ICashSessionGuard); diğer tiplerde açık
        /// bir oturum varsa POS mutabakatı için yine de damgalanır, yoksa null kalır.
        /// </summary>
        public Guid? CashSessionId { get; private set; }

        private Payment()
        {
        }

        internal Payment(
            Guid id,
            Guid orderId,
            PaymentType paymentType,
            decimal amount,
            decimal tip,
            DateTime paidAt,
            Guid? receivedByUserId,
            Guid? cashSessionId
        ) : base(id)
        {
            OrderId = orderId;
            Type = paymentType;

            if (amount <= 0)
            {
                throw new BusinessException(OrderErrorCodes.PaymentAmountMustBePositive)
                    .WithData("Amount", amount);
            }

            if (tip < 0)
            {
                throw new BusinessException(OrderErrorCodes.TipCannotBeNegative)
                    .WithData("Tip", tip);
            }

            Amount = amount;
            Tip = tip;
            PaidAt = paidAt;
            ReceivedByUserId = receivedByUserId;
            CashSessionId = cashSessionId;
        }
    }
}
