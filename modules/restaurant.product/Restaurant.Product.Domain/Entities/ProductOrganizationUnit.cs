using Restaurant.Inventory;
using Restaurant.Shared.Organizations;
using System;
using Volo.Abp;
using Volo.Abp.Domain.Entities.Auditing;
using Volo.Abp.MultiTenancy;

namespace Restaurant.Products.Entities
{
    /// <summary>
    /// bkz. REST-203 - ProductVariant ile OrganizationUnit arasındaki şubeye özel kayıt (eskiden
    /// Product ile kurulurdu; artık "satışa açık" varyant bazlı bir kavram). Bir satırın varlığı
    /// tek başına "satışa açık" anlamına gelmez (bkz. IsAvailableForSale) - maliyet (Cost) o
    /// şubede henüz satışa açılmamış bir varyant için de hesaplanıp saklanabilir (bkz.
    /// RecipeAppService).
    /// </summary>
    public class ProductOrganizationUnit : FullAuditedAggregateRoot<Guid>, IMultiTenant, IMultiOrganizationUnit
    {
        public Guid ProductVariantId { get; private set; }

        /// <summary>
        /// Bu ürün bu şubede satışa açık mı? Eskiden satır varlığı (+ soft-delete) bu anlama
        /// geliyordu; Cost artık satırın varlığından bağımsız da set edilebildiğinden ayrı bir
        /// alanla temsil ediliyor.
        /// </summary>
        public bool IsAvailableForSale { get; private set; }

        /// <summary>
        /// Bu şubedeki reçete(ler)den hesaplanan birim maliyet (bkz. RecipeAppService,
        /// Ingredient.UnitCost üzerinden - IngredientDefinition'da maliyet tutulmaz).
        /// </summary>
        public decimal? Cost { get; private set; }

        public string? Currency { get; private set; }

        /// <summary>
        /// bkz. REST-178 - bu maliyeti hangi reçete (ve o andaki versiyon numarası - REST-177)
        /// yazdı. `Cost` null olduğunda (hiç hesaplanmamış/temizlenmiş) bu alanlar da null'dur.
        /// FK YOK - Product modülü Recipe modülüne bağımlı değil (mevcut ilişkilerle aynı desen).
        /// </summary>
        public Guid? SourceRecipeId { get; private set; }

        public int? SourceRecipeVersionNumber { get; private set; }

        /// <summary>
        /// bkz. REST-179 - türetilen alerjen listesine ELLE eklenen alerjen(ler)/çapraz bulaşma
        /// uyarısı. Şubeye özeldir (aynı fırın/fritoz fiziksel bir şube gerçeğidir) ve otomatik
        /// türetme tarafından ASLA silinmez/ezilmez - gösterilen liste türetilen ∪ bu alan.
        /// </summary>
        public AllergenType ManualAllergenTags { get; private set; }

        public string? ManualCrossContaminationNote { get; private set; }

        public Guid? TenantId { get; set; }

        public Guid OrganizationUnitId { get; set; }

        protected ProductOrganizationUnit() { }

        public ProductOrganizationUnit(
            Guid id,
            Guid productVariantId,
            Guid organizationUnitId
        ) : base(id)
        {
            ProductVariantId = productVariantId;
            OrganizationUnitId = organizationUnitId;
            IsAvailableForSale = false;
        }

        public void Enable()
        {
            IsAvailableForSale = true;
        }

        public void Disable()
        {
            IsAvailableForSale = false;
        }

        public void UpdateCost(decimal cost, string currency, Guid sourceRecipeId, int sourceRecipeVersionNumber)
        {
            if (cost < 0)
                throw new ArgumentException("Cost cannot be negative");

            Cost = cost;
            Currency = currency;
            SourceRecipeId = sourceRecipeId;
            SourceRecipeVersionNumber = sourceRecipeVersionNumber;
        }

        /// <summary>
        /// Maliyeti bilinmez duruma getir (ör. bu şubede bu ürünü hesaplayan son reçete silindiğinde).
        /// 0 ile karıştırılmamalı: 0 "ücretsiz" anlamına gelir, null ise "hesaplanmamış/geçersiz" demektir.
        /// </summary>
        public void ClearCost()
        {
            Cost = null;
            SourceRecipeId = null;
            SourceRecipeVersionNumber = null;
        }

        /// <summary>bkz. ManualAllergenTags - not vermeden sadece etiket, ya da yalnızca not (ör. "fındık izi içerebilir") verilebilir.</summary>
        public void SetManualAllergenInfo(AllergenType allergenTags, string? crossContaminationNote)
        {
            ManualAllergenTags = allergenTags;
            ManualCrossContaminationNote = crossContaminationNote;
        }
    }
}
