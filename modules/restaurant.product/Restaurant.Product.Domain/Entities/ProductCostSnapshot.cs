using Restaurant.Shared.Organizations;
using System;
using Volo.Abp.Domain.Entities.Auditing;
using Volo.Abp.MultiTenancy;

namespace Restaurant.Products.Entities
{
    /// <summary>
    /// Bir ürün varyantının şube bazındaki maliyet geçmişini izleyen salt-eklenebilir anlık görüntü kaydını temsil eder. Maliyetin hangi reçete ve versiyondan geldiğini takip etmeyi sağlar.
    /// </summary>
    public class ProductCostSnapshot : CreationAuditedAggregateRoot<Guid>, IMultiTenant, IMultiOrganizationUnit
    {
        public Guid ProductVariantId { get; private set; }

        public decimal Cost { get; private set; }

        public string Currency { get; private set; }

        public Guid SourceRecipeId { get; private set; }

        public int SourceRecipeVersionNumber { get; private set; }

        public Guid? TenantId { get; private set; }

        public Guid OrganizationUnitId { get; set; }

        private ProductCostSnapshot() { }

        public ProductCostSnapshot(
            Guid id,
            Guid productVariantId,
            decimal cost,
            string currency,
            Guid organizationUnitId,
            Guid sourceRecipeId,
            int sourceRecipeVersionNumber
        ) : base(id)
        {
            ProductVariantId = productVariantId;
            Cost = cost;
            Currency = currency;
            OrganizationUnitId = organizationUnitId;
            SourceRecipeId = sourceRecipeId;
            SourceRecipeVersionNumber = sourceRecipeVersionNumber;
        }
    }
}
