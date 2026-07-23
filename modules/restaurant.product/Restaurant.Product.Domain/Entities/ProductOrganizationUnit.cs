using Restaurant.Shared.Organizations;
using System;
using Volo.Abp.Domain.Entities.Auditing;
using Volo.Abp.MultiTenancy;

namespace Restaurant.Products.Entities
{
    /// <summary>
    /// Product ile OrganizationUnit arasındaki ara tablo. Bir satırın varlığı,
    /// ilgili ürünün ilgili şubede satışa açık olduğu anlamına gelir.
    /// </summary>
    public class ProductOrganizationUnit : FullAuditedAggregateRoot<Guid>, IMultiTenant, IMultiOrganizationUnit
    {
        public Guid ProductId { get; private set; }

        public Guid? TenantId { get; set; }

        public Guid OrganizationUnitId { get; set; }

        protected ProductOrganizationUnit() { }

        public ProductOrganizationUnit(
            Guid id,
            Guid productId,
            Guid organizationUnitId
        ) : base(id)
        {
            ProductId = productId;
            OrganizationUnitId = organizationUnitId;
        }
    }
}
