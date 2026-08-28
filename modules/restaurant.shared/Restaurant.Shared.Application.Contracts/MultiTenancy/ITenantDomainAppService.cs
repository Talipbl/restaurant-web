using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Restaurant.Shared.Dtos;
using Volo.Abp.Application.Services;

namespace Restaurant.Shared.MultiTenancy
{
    /// <summary>
    /// kiracıya bağlanmış özel alan adlarının yönetimi.
    /// </summary>
    public interface ITenantDomainAppService : IApplicationService
    {
        Task<List<TenantDomainDto>> GetListAsync(Guid tenantId);

        Task<TenantDomainDto> CreateAsync(CreateTenantDomainDto input);

        Task DeleteAsync(Guid id);

        Task<TenantDomainDto> SetPrimaryAsync(Guid id);

        /// <summary>"Şimdi doğrula" eylemi; Pending ya da Failed kayıt için de çağrılabilir.</summary>
        Task<VerifyTenantDomainResultDto> VerifyAsync(Guid id);
    }
}
