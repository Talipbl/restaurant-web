using Restaurant.Shared.Enums;

namespace Restaurant.Products.Entities
{
    /// <summary>
    /// Kampanya'nın geçerli olduğu tek bir satış kanalı (bkz. REST-180 SalesChannel - PAYLAŞILAN
    /// enum). Campaign.SalesChannels koleksiyonu boşsa kampanya tüm kanallarda geçerlidir; dolu ise
    /// yalnızca listelenen kanallarda geçerlidir (bkz. Campaign.AppliesToAllChannels/IsAvailableForChannel).
    /// Kendi kimliği yok - (CampaignId, Channel) bileşik anahtarı yeterli (MenuSalesChannel İLE AYNI desen).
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
