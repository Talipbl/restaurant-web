using System;

namespace Restaurant.Products.Entities
{
    /// <summary>
    /// Kampanyanın hedeflediği kategori kapsamını temsil eder. Kategori eşleşmesi doğrudan bu kategoriye ait ürünler için geçerlidir.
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
