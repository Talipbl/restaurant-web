using System;
using Volo.Abp;
using Volo.Abp.Domain.Entities;
using Volo.Abp.MultiTenancy;

namespace Restaurant.Order.Entities
{
    /// <summary>
    /// bkz. REST-217 - Order aggregate'inin ÇOCUĞU olarak kalır (bağımsız aggregate root DEĞİL -
    /// aksi halde Order.AddPayment'taki fazla ödeme kontrolü, iki eşzamanlı yazarın kendi
    /// aggregate'inde geçerli görünüp toplamda TotalAmount'ı aşmasına açık kalırdı; bkz. REST-217
    /// açıklaması "Neden aggregate ROOT olmuyor"). AMA artık [Owned] DEĞİL - kendi Guid PK'sı ve
    /// kendi tablosu olan normal bir entity: kasa oturumu/gün sonu/bahşiş raporlarının (REST-219/
    /// 220/227) ihtiyaç duyduğu Payment-düzeyinde gruplama (oturum, kasiyer, ödeme tipi, saat)
    /// owned tipte bağımsız DbSet olmadığı için ancak Order'ları belleğe çekerek yapılabiliyordu.
    ///
    /// Yazma/okuma ayrımı BİLEREK derleme zamanı garantisi: constructor internal KALDI - Order,
    /// Application katmanından AYRI bir assembly'de olduğundan `new Payment(...)` Application'dan
    /// derlenmez, TEK yazma yolu Order.AddPayment'tır. Repository ise yalnızca
    /// IReadOnlyRepository&lt;Payment, Guid&gt; olarak sunulur (bkz. OrderEntityFrameworkCoreModule -
    /// IOrderDbContext'te BİLİNÇLİ olarak DbSet&lt;Payment&gt; YOK, aksi halde ABP'nin
    /// AddDefaultRepositories(includeAllEntities:true) konvansiyonu yazılabilir
    /// IRepository&lt;Payment, Guid&gt;'i de otomatik kaydederdi); Order.Payments navigasyonu okuma
    /// için yeterli, doğrudan sorgu gereken raporlar (kasa oturumu bazlı toplamlar) bu salt-okunur
    /// repository'yi kullanır.
    /// </summary>
    public class Payment : Entity<Guid>, IMultiTenant
    {
        public Guid? TenantId { get; private set; }

        public Guid OrderId { get; private set; }

        public PaymentType Type { get; private set; }

        public decimal Amount { get; private set; }

        /// <summary>
        /// Bahşiş - sipariş tutarına (TotalAmount) DAHİL DEĞİL, fazla ödeme kontrolünü
        /// (Order.AddPayment - Amount TotalAmount'ı aşamaz) bozmaz. Faz 5'te ayrı raporlanır (Ö5).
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
