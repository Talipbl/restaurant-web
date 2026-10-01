using Restaurant.Shared.Enums;
using Restaurant.Shared.Organizations;
using System;
using Volo.Abp;
using Volo.Abp.Domain.Entities.Auditing;
using Volo.Abp.MultiTenancy;

namespace Restaurant.Products.Entities
{
    /// <summary>
    /// Bir ürün varyantının belirli bir şube ve satış kanalına özel fiyatlandırmasını temsil eder. Şube veya kanala özel fiyat tanımlanmadığında varyantın varsayılan fiyatı geçerli olur.
    /// </summary>
    public class ProductVariantPrice : FullAuditedAggregateRoot<Guid>, IMultiTenant, IMultiOrganizationUnit
    {
        public Guid ProductVariantId { get; private set; }

        public Guid OrganizationUnitId { get; set; }

        /// <summary>Fiyatın geçerli olduğu satış kanalı. Boş ise ilgili şubedeki tüm kanallar için geçerli varsayılandır.</summary>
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
