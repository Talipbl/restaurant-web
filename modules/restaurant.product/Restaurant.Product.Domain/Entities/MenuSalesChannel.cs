using Restaurant.Shared.Enums;

namespace Restaurant.Products.Entities
{
    /// <summary>
    /// Menünün geçerli olduğu satış kanalını temsil eder. Liste boş olduğunda menü tüm kanallarda geçerli kabul edilir.
    /// </summary>
    public class MenuSalesChannel
    {
        public SalesChannel Channel { get; private set; }

        private MenuSalesChannel() { }

        public MenuSalesChannel(SalesChannel channel)
        {
            Channel = channel;
        }
    }
}
