using System;
using Volo.Abp.Domain.Entities.Auditing;
using Volo.Abp.MultiTenancy;

namespace Restaurant.Products.Entities
{
    /// <summary>
    /// Ürün ile seçenek grubu arasındaki çoka çok ilişkiyi temsil eder. Bir ürünün hangi seçenek gruplarına sahip olduğunu ve bunların görüntülenme sırasını belirler.
    /// </summary>
    public class ProductModifierGroupAssignment : FullAuditedAggregateRoot<Guid>, IMultiTenant
    {
        public Guid ProductId { get; private set; }

        public Guid ModifierGroupId { get; private set; }

        public int DisplayOrder { get; private set; }

        public Guid? TenantId { get; private set; }

        protected ProductModifierGroupAssignment() { }

        public ProductModifierGroupAssignment(
            Guid id,
            Guid productId,
            Guid modifierGroupId,
            int displayOrder = 0
        ) : base(id)
        {
            ProductId = productId;
            ModifierGroupId = modifierGroupId;
            DisplayOrder = displayOrder;
        }

        public void SetDisplayOrder(int order)
        {
            DisplayOrder = order;
        }
    }
}
