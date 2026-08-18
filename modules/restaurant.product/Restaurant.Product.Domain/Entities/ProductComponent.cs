using System;
using Volo.Abp.Domain.Entities.Auditing;
using Volo.Abp.MultiTenancy;

namespace Restaurant.Products.Entities
{
    /// <summary>
    /// bkz. REST-184 - bir kombo/set menü varyantının (StockMode=Composite) bileşeni: BAŞKA bir
    /// ProductVariant'tan ne kadar. BAĞIMSIZ bir aggregate root - ProductVariantPrice/ModifierOption
    /// İLE AYNI desen (bileşen listesi tam-liste-diff'lenecek, EF owned-koleksiyon karışık ekle/
    /// güncelle riskinden kaçınmak için, bkz. ModifierOption sınıf üstü açıklaması).
    ///
    /// Doğrudan döngü (ComponentProductVariantId == ProductVariantId) burada anlık reddedilir;
    /// TRANSİTİF döngüler (A -> B -> A) ve derinlik aşımı, Recipe.AddSubRecipe/RecipeAppService'in
    /// İKİ KATMANLI savunmasıyla AYNI şekilde, application katmanında (ProductVariantsAppService.
    /// SetComponentsAsync) BFS ile tespit edilir - burası yalnızca en bariz/anlık hatayı yakalar.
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
