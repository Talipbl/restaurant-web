namespace Restaurant.Order.Dtos
{
    /// <summary>Sipariş toplamına uygulanacak indirim (satırlara pro-rata dağıtılır, bkz. Order.ApplyDiscount).</summary>
    public class ApplyDiscountDto
    {
        public decimal Amount { get; set; }
    }
}
