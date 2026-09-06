using Restaurant.Shared.Enums;

namespace Restaurant.Products.Entities
{
    /// <summary>
    /// Kampanyanın geçerli olduğu satış kanalını temsil eder. Liste boş olduğunda kampanya tüm satış kanallarında geçerli kabul edilir.
    /// </summary>
    public class CampaignSalesChannel
    {
        public SalesChannel Channel { get; private set; }

        private CampaignSalesChannel() { }

        public CampaignSalesChannel(SalesChannel channel)
        {
            Channel = channel;
        }
    }
}
