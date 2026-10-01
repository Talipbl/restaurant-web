using System;

namespace Restaurant.Products.Entities
{
    /// <summary>
    /// Kampanyanın hedeflediği menü kapsamını temsil eder. İlgili menüde yer alan ürün varyantları için indirim uygulanmasını sağlar.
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
