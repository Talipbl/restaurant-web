namespace Restaurant.Order.Dtos
{
    /// <summary>
    /// bkz. REST-216 - CashSessionAppService.CloseAsync'in beklenen nakit hesabı ve ödeme tipi
    /// kırılımı için sorduğu, o kasa oturumuna damgalı ödemelerin toplamı (cross-module - Shared,
    /// Payment'a doğrudan erişemez, bkz. IOrderAppService.GetCashSessionPaymentSummaryAsync).
    /// </summary>
    public class CashSessionPaymentSummaryDto
    {
        public decimal CashAmount { get; set; }

        public decimal CardAmount { get; set; }

        public decimal MealCardAmount { get; set; }

        public decimal OtherAmount { get; set; }

        /// <summary>Yalnızca PaymentType.Cash ödemelerin bahşiş toplamı.</summary>
        public decimal CashTipTotal { get; set; }
    }
}
