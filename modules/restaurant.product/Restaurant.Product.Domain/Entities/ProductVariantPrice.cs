using Restaurant.Shared.Enums;
using Restaurant.Shared.Organizations;
using System;
using Volo.Abp;
using Volo.Abp.Domain.Entities.Auditing;
using Volo.Abp.MultiTenancy;

namespace Restaurant.Products.Entities
{
    /// <summary>
    /// bkz. REST-180 - bir ProductVariant'ın belirli bir şube+kanal kombinasyonundaki fiyat
    /// override'ı. ProductOrganizationUnit ile AYNI desende ayrı bir aggregate root - fiyatın
    /// varlığı/anlamı, ProductOrganizationUnit'in "satışa açık mı" kavramından TAMAMEN bağımsız
    /// (bir varyant bu şubede satışa kapalı olsa bile şube+kanal fiyatı tanımlı kalabilir).
    ///
    /// OrganizationUnitId HER ZAMAN dolu - fallback zincirinde "yalnızca kanal, şubeden bağımsız"
    /// katmanı YOK (bkz. ProductManager.GetEffectivePriceAsync): varyant+şube+kanal → varyant+şube
    /// (SalesChannel=null) → ProductVariant.Price (varsayılan, bu tablonun dışında).
    /// </summary>
    public class ProductVariantPrice : FullAuditedAggregateRoot<Guid>, IMultiTenant, IMultiOrganizationUnit
    {
        public Guid ProductVariantId { get; private set; }

        public Guid OrganizationUnitId { get; set; }

        /// <summary>null = bu şubede TÜM kanallar için varsayılan (kanala özel bir kayıt yoksa buna düşülür).</summary>
        public SalesChannel? SalesChannel { get; private set; }

        public decimal Price { get; private set; }

        public Guid? TenantId { get; set; }

        protected ProductVariantPrice() { }

        public ProductVariantPrice(
            Guid id,
            Guid productVariantId,
            Guid organizationUnitId,
            SalesChannel? salesChannel,
            decimal price
        ) : base(id)
        {
            ProductVariantId = productVariantId;
            OrganizationUnitId = organizationUnitId;
            SalesChannel = salesChannel;
            SetPrice(price);
        }

        public void SetPrice(decimal price)
        {
            if (price < 0)
            {
                throw new ArgumentException("Price cannot be negative");
            }

            Price = price;
        }
    }
}
