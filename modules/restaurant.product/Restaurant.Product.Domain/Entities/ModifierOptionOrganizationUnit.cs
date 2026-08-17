using Restaurant.Shared.Organizations;
using System;
using Volo.Abp;
using Volo.Abp.Domain.Entities.Auditing;
using Volo.Abp.MultiTenancy;

namespace Restaurant.Products.Entities
{
    /// <summary>
    /// bkz. REST-183b - bir ModifierOption'ın belirli bir şubedeki satış uygunluğu + fiyatı.
    /// ProductOrganizationUnit İLE AYNI desen: bir satırın varlığı tek başına satışa açık anlamına
    /// gelmez (bkz. IsAvailableForSale), ama ProductVariantPrice'tan FARKLI olarak burada kanal
    /// boyutu ve tenant-geneli bir varsayılan fiyat katmanı YOK - satır yoksa (veya IsAvailableForSale
    /// false ise) o opsiyon o şubede hiç seçilemez (bkz. OrderManager.ResolveModifierSelectionsAsync).
    /// </summary>
    public class ModifierOptionOrganizationUnit : FullAuditedAggregateRoot<Guid>, IMultiTenant, IMultiOrganizationUnit
    {
        public Guid ModifierOptionId { get; private set; }

        public Guid OrganizationUnitId { get; set; }

        public bool IsAvailableForSale { get; private set; }

        public decimal ExtraCharge { get; private set; }

        public Guid? TenantId { get; set; }

        protected ModifierOptionOrganizationUnit() { }

        public ModifierOptionOrganizationUnit(
            Guid id,
            Guid modifierOptionId,
            Guid organizationUnitId
        ) : base(id)
        {
            ModifierOptionId = modifierOptionId;
            OrganizationUnitId = organizationUnitId;
            IsAvailableForSale = false;
            ExtraCharge = 0;
        }

        public void SetExtraCharge(decimal extraCharge)
        {
            if (extraCharge < 0)
            {
                throw new ArgumentException("ExtraCharge cannot be negative");
            }

            ExtraCharge = extraCharge;
        }

        public void Enable()
        {
            IsAvailableForSale = true;
        }

        public void Disable()
        {
            IsAvailableForSale = false;
        }
    }
}
