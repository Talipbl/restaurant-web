using System;

namespace Restaurant.Products.Entities
{
    /// <summary>
    /// Kampanya'nın hedeflediği tek bir ProductCategory (bkz. REST-185 - "tüm Pizzalar %10" gibi
    /// kategori-seviyeli kapsam, tam eşleşme - alt kategorileri KAPSAMAZ). Campaign.ProductVariants/
    /// Categories/Menus üçü de boşsa kampanya tüm ürünlere uygular - bkz. Campaign.IsApplicableToVariant.
    /// </summary>
    public class CampaignCategory
    {
        public Guid Id { get; private set; }

        public Guid CategoryId { get; private set; }

        private CampaignCategory() { }

        public CampaignCategory(Guid id, Guid categoryId)
        {
            Id = id;
            CategoryId = categoryId;
        }
    }
}
