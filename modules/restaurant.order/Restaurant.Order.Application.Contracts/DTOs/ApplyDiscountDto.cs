namespace Restaurant.Order.Dtos
{
    /// <summary>bkz. REST-204 - sipariş toplamına uygulanacak indirim (satırlara pro-rata dağıtılır, bkz. Order.ApplyDiscount).</summary>
    public class ApplyDiscountDto
    {
        public decimal Amount { get; set; }
    }
}
