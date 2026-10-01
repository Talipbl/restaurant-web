using System;
using Volo.Abp.Domain.Entities.Auditing;
using Volo.Abp.MultiTenancy;

namespace Restaurant.Products.Entities
{
    /// <summary>
    /// Kombo veya set menü varyantlarının alt bileşenlerini ve miktarlarını temsil eder. Bir bileşenin doğrudan kendine referans vermesi engellenir.
    /// </summary>
    public class ProductComponent : FullAuditedAggregateRoot<Guid>, IMultiTenant
    {
        public Guid ProductVariantId { get; private set; }

        public Guid ComponentProductVariantId { get; private set; }

        public decimal Quantity { get; private set; }

        public Guid? TenantId { get; private set; }

        protected ProductComponent() { }

        public ProductComponent(
            Guid id,
            Guid productVariantId,
            Guid componentProductVariantId,
            decimal quantity
        ) : base(id)
        {
            if (componentProductVariantId == productVariantId)
            {
                throw new ArgumentException("A composite variant cannot reference itself as a component");
            }

            ProductVariantId = productVariantId;
            ComponentProductVariantId = componentProductVariantId;
            SetQuantity(quantity);
        }

        public void SetQuantity(decimal quantity)
        {
            if (quantity <= 0)
            {
                throw new ArgumentException("Quantity must be positive");
            }

            Quantity = quantity;
        }
    }
}
