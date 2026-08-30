using System;
using Volo.Abp;
using Volo.Abp.Domain.Entities.Auditing;
using Volo.Abp.MultiTenancy;

namespace Restaurant.Shared.Entities
{
    /// <summary>
    /// Şube için iş günü başlangıç saatini temsil eder. Bu, bir şubenin iş gününün hangi saatte başladığını belirler. Örneğin, bir şube 06:00'da açılıyorsa, bu ayar 6 olarak belirlenir. Bu ayar, şubenin iş gününün başlangıcını ve kapanışını doğru bir şekilde yönetmek için kullanılır.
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
