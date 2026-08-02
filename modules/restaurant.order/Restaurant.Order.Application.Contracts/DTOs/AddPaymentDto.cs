namespace Restaurant.Order.Dtos
{
    public class AddPaymentDto
    {
        public PaymentType PaymentType { get; set; }

        public decimal Amount { get; set; }

        public decimal Tip { get; set; }
    }
}
