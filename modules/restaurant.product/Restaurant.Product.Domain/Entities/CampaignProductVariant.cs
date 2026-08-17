using System;

namespace Restaurant.Products.Entities
{
    /// <summary>
    /// Kampanya'nın DOĞRUDAN hedeflediği tek bir ProductVariant (bkz. REST-185 - "sadece Büyük boy
    /// %20" gibi varyant-seviyeli kapsam). Campaign.ProductVariants/Categories/Menus üçü de boşsa
    /// kampanya tüm ürünlere uygular - bkz. Campaign.IsApplicableToVariant.
    /// </summary>
    public class CampaignProductVariant
    {
        public Guid Id { get; private set; }

        public Guid ProductVariantId { get; private set; }

        private CampaignProductVariant() { }

        public CampaignProductVariant(Guid id, Guid productVariantId)
        {
            Id = id;
            ProductVariantId = productVariantId;
        }
    }
}
