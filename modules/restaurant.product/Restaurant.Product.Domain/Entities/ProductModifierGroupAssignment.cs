using System;
using Volo.Abp.Domain.Entities.Auditing;
using Volo.Abp.MultiTenancy;

namespace Restaurant.Products.Entities
{
    /// <summary>
    /// bkz. REST-183 - Product ile paylaşılan master data olan ModifierGroup arasındaki atama
    /// (join). ProductOrganizationUnit'in şube-atama deseniyle AYNI - bir ModifierGroup birden
    /// fazla ürüne atanabilir, bir ürün birden fazla ModifierGroup'a sahip olabilir (M:N).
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
