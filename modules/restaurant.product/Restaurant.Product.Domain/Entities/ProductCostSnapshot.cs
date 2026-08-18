using Restaurant.Shared.Organizations;
using System;
using Volo.Abp.Domain.Entities.Auditing;
using Volo.Abp.MultiTenancy;

namespace Restaurant.Products.Entities
{
    /// <summary>
    /// bkz. REST-178 - `ProductOrganizationUnit.Cost` her GERÇEKTEN değiştiğinde (ilk kez
    /// hesaplandığında da dahil) yazılan, geçmişe dönük SENKRON bir kayıt - "geçen ay bu ürün ne
    /// kadardı" sorusunu cevaplamak ve maliyetin hangi reçete/versiyondan geldiğini izlemek için.
    /// StockTransaction/IngredientCostHistory ile aynı felsefe (immutable, append-only).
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
