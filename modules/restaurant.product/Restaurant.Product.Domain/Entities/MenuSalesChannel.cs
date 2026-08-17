using Restaurant.Shared.Enums;

namespace Restaurant.Products.Entities
{
    /// <summary>
    /// Menü'nün geçerli olduğu tek bir satış kanalı (bkz. REST-180 SalesChannel - PAYLAŞILAN enum).
    /// Menu.SalesChannels koleksiyonu boşsa menü tüm kanallarda geçerlidir; dolu ise yalnızca
    /// listelenen kanallarda geçerlidir (bkz. Menu.AppliesToAllChannels/IsAvailableForChannel).
    /// Kendi kimliği yok - (MenuId, Channel) bileşik anahtarı yeterli (ModifierIngredientDelta İLE AYNI desen).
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
