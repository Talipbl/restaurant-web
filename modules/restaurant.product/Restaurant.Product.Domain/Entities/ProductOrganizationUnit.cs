using Restaurant.Inventory;
using Restaurant.Shared.Organizations;
using System;
using Volo.Abp;
using Volo.Abp.Domain.Entities.Auditing;
using Volo.Abp.MultiTenancy;

namespace Restaurant.Products.Entities
{
    /// <summary>
    /// Ürün varyantının şubeye özel satış durumu, maliyet ve alerjen bilgilerini temsil eder. Şube bazlı satışa açma ve maliyet yönetimi bu varlık üzerinden yürütülür.
    /// </summary>
    public class ProductOrganizationUnit : FullAuditedAggregateRoot<Guid>, IMultiTenant, IMultiOrganizationUnit
    {
        public Guid ProductVariantId { get; private set; }

        /// <summary>
        /// Varyantın ilgili şubede satışa açık olup olmadığını belirtir.
        /// </summary>
        public bool IsAvailableForSale { get; private set; }

        /// <summary>
        /// İlgili şubedeki reçetelerden hesaplanan birim maliyet.
        /// </summary>
        public decimal? Cost { get; private set; }

        public string? Currency { get; private set; }

        /// <summary>
        /// Birim maliyetin hesaplandığı kaynak reçete kimliği. Maliyet sıfırlandığında bu alan da temizlenir.
        /// </summary>
        public Guid? SourceRecipeId { get; private set; }

        public int? SourceRecipeVersionNumber { get; private set; }

        /// <summary>
        /// Şube bazında elle eklenen alerjen etiketleri ve çapraz bulaşma riskleri. Otomatik türetilen alerjen listesiyle birleştirilerek sunulur.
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
        /// Şubeye ait maliyet ve kaynak reçete bilgilerini sıfırlar.
        /// </summary>
        public void ClearCost()
        {
            Cost = null;
            SourceRecipeId = null;
            SourceRecipeVersionNumber = null;
        }

        /// <summary>Şubeye özel elle girilen alerjen etiketlerini ve çapraz bulaşma notunu günceller.</summary>
        public void SetManualAllergenInfo(AllergenType allergenTags, string? crossContaminationNote)
        {
            ManualAllergenTags = allergenTags;
            ManualCrossContaminationNote = crossContaminationNote;
        }
    }
}
