using System;
using Volo.Abp;
using Volo.Abp.Domain.Entities.Auditing;
using Volo.Abp.MultiTenancy;

namespace Restaurant.Shared.Entities
{
    /// <summary>
    /// bkz. REST-215 - şube başına iş günü başlangıç saati. BranchOperationState ile AYNI kimlik
    /// deseni: Id, OrganizationUnit'in Guid'i ile aynıdır (şube başına en fazla bir satır) - ayrı
    /// bir alan setinin (Id + OrganizationUnitId) çakışma/bulma karmaşasına gerek yok, ve guard
    /// rastgele bir ouId için ambient OU filtresine takılmadan sorgu yapabilmeli (bkz.
    /// BranchOperationState sınıf dokümanındaki AYNI gerekçe - bilinçli olarak
    /// IMultiOrganizationUnit implemente ETMEZ).
    /// </summary>
    public class BranchDaySettings : FullAuditedAggregateRoot<Guid>, IMultiTenant
    {
        public const int DefaultDayStartHour = 6;

        public Guid? TenantId { get; private set; }

        /// <summary>Id'nin takma adı - okunabilirlik için. Ayrı bir sütun değildir.</summary>
        public Guid OrganizationUnitId => Id;

        /// <summary>Saat, 0-23 arası (ör. 6 = 06:00). Bu saatten önceki hareketler bir önceki iş gününe yazılır.</summary>
        public int DayStartHour { get; private set; }

        protected BranchDaySettings()
        {
        }

        public BranchDaySettings(Guid organizationUnitId, int dayStartHour) : base(organizationUnitId)
        {
            SetDayStartHour(dayStartHour);
        }

        public void SetDayStartHour(int dayStartHour)
        {
            if (dayStartHour is < 0 or > 23)
            {
                throw new BusinessException(SharedErrorCodes.BusinessDayInvalidStartHour)
                    .WithData("DayStartHour", dayStartHour);
            }

            DayStartHour = dayStartHour;
        }
    }
}
