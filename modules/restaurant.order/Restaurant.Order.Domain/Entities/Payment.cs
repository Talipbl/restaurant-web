using System;
using Microsoft.EntityFrameworkCore;
using Volo.Abp;

namespace Restaurant.Order.Entities
{
    /// <summary>
    /// Order'ın owned koleksiyonu; kendi başına repository'si yok, yaşam döngüsü Order'a bağlı
    /// (bkz. OrderLine - aynı desen). Id, DB tarafından üretilir (OwnsMany + ValueGeneratedOnAdd).
    /// PaidAt çağıran taraftan (bkz. OrderManager - Clock.Now) geliyor; Order saf domain nesnesi
    /// olarak DI/Clock'a bağımlı değil.
    ///
    /// [Owned]: Order'da birden fazla owned koleksiyon (Lines + Payments) olduğunda, EF Core'un
    /// RelationshipDiscoveryConvention'ı ConfigureByConvention() sonrası, henüz hiçbiri açıkça
    /// OwnsMany ile "sahiplenilmeden" ÖNCE bunları BAĞIMSIZ (owned olmayan) entity olarak keşfedip
    /// - gözlemsel olarak NON-DETERMİNİSTİK biçimde - "already configured as non-owned" hatasına
    /// yol açabiliyor (bkz. https://aka.ms/efcore-docs-owned). [Owned] attribute'u bu belirsizliği
    /// convention aşamasından önce, kesin olarak ortadan kaldırıyor.
    /// </summary>
    [Owned]
    public class Payment
    {
        public int Id { get; private set; }

        public PaymentType Type { get; private set; }

        public decimal Amount { get; private set; }

        /// <summary>
        /// Bahşiş - sipariş tutarına (TotalAmount) DAHİL DEĞİL, fazla ödeme kontrolünü
        /// (Order.AddPayment - Amount TotalAmount'ı aşamaz) bozmaz. Faz 5'te ayrı raporlanır (Ö5).
        /// </summary>
        public decimal Tip { get; private set; }

        public DateTime PaidAt { get; private set; }

        private Payment() { }

        internal Payment(PaymentType paymentType, decimal amount, decimal tip, DateTime paidAt)
        {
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
        }
    }
}
