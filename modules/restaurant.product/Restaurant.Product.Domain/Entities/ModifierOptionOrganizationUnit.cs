using Restaurant.Shared.Organizations;
using System;
using Volo.Abp;
using Volo.Abp.Domain.Entities.Auditing;
using Volo.Abp.MultiTenancy;

namespace Restaurant.Products.Entities
{
    /// <summary>
    /// Bir seçeneğin belirli bir şubedeki satış uygunluğunu ve ek fiyatını temsil eder. İlgili şubede satılabilirlik durumunu ve şubeye özel ek ücreti belirler.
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
