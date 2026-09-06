using System;
using Volo.Abp.Domain.Entities.Auditing;
using Volo.Abp.MultiTenancy;

namespace Restaurant.Products.Entities
{
    /// <summary>
    /// Menü ile ürün varyantı arasındaki çoka çok ilişkiyi temsil eder. Bir ürün varyantının menü içindeki yerini ve görüntülenme sırasını belirler.
    /// </summary>
    public class MenuItem : FullAuditedAggregateRoot<Guid>, IMultiTenant
    {
        public Guid MenuId { get; private set; }

        public Guid ProductVariantId { get; private set; }

        public int DisplayOrder { get; private set; }

        public Guid? TenantId { get; private set; }

        protected MenuItem() { }

        public MenuItem(
            Guid id,
            Guid menuId,
            Guid productVariantId,
            int displayOrder = 0
        ) : base(id)
        {
            MenuId = menuId;
            ProductVariantId = productVariantId;
            DisplayOrder = displayOrder;
        }

        public void SetDisplayOrder(int order)
        {
            DisplayOrder = order;
        }
    }
}
