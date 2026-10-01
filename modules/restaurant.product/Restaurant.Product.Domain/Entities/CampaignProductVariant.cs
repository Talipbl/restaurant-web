using System;

namespace Restaurant.Products.Entities
{
    /// <summary>
    /// Kampanyanın doğrudan hedeflediği ürün varyantını temsil eder. Belirtilen varyant için kampanyanın geçerli olmasını sağlar.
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
