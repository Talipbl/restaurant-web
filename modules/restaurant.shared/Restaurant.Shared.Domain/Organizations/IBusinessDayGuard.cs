using System;
using System.Threading.Tasks;

namespace Restaurant.Shared.Organizations
{
    /// <summary>
    /// İş günü doğrulama işlemlerini sağlayan servis. Bu servis, bir organizasyon biriminin iş gününün açık olup olmadığını kontrol etme ve iş günü açık değilse uygun bir istisna fırlatma işlemlerini gerçekleştirir.
    /// </summary>
    public interface IBusinessDayGuard
    {
        Task<bool> IsDayOpenAsync(Guid organizationUnitId);

        /// <summary>Şubenin iş günü açık değilse <see cref="Volo.Abp.BusinessException"/> fırlatır.</summary>
        Task EnsureDayOpenAsync(Guid organizationUnitId);
    }
}
