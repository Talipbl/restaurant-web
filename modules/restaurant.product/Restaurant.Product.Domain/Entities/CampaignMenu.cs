using System;

namespace Restaurant.Products.Entities
{
    /// <summary>
    /// Kampanya'nın hedeflediği tek bir Menu (bkz. REST-185 - "Öğle Menüsü'ndeki tüm ürünler %15"
    /// gibi menü-seviyeli kapsam; bir varyantın bu menüde olup olmadığı OrderManager'ın MenuItem'dan
    /// çözdüğü variantMenuIds ile karşılaştırılır - bkz. Campaign.IsApplicableToVariant). Product.Domain
    /// içi - Menu zaten aynı projede, cross-module referans YOK. Campaign.ProductVariants/Categories/
    /// Menus üçü de boşsa kampanya tüm ürünlere uygular.
    /// </summary>
    public class CampaignMenu
    {
        public Guid Id { get; private set; }

        public Guid MenuId { get; private set; }

        private CampaignMenu() { }

        public CampaignMenu(Guid id, Guid menuId)
        {
            Id = id;
            MenuId = menuId;
        }
    }
}
