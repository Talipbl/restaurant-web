using System;

namespace Restaurant.Order.Dtos
{
    public class PaymentDto
    {
        public Guid Id { get; set; }

        public PaymentType Type { get; set; }

        public decimal Amount { get; set; }

        public decimal Tip { get; set; }

        public DateTime PaidAt { get; set; }

        /// <summary>bkz. REST-217 - geçmiş ödemelerde null ("bilinmiyor"), sahte değer atanmaz.</summary>
        public Guid? ReceivedByUserId { get; set; }

        public Guid? CashSessionId { get; set; }
    }
}
