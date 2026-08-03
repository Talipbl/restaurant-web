using System;

namespace Restaurant.Order.Dtos
{
    public class PaymentDto
    {
        public int Id { get; set; }

        public PaymentType Type { get; set; }

        public decimal Amount { get; set; }

        public decimal Tip { get; set; }

        public DateTime PaidAt { get; set; }
    }
}
