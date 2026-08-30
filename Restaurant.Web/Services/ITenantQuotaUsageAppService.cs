using System.Collections.Generic;
using System.Threading.Tasks;
using Restaurant.Web.Services.Dtos;
using Volo.Abp.Application.Services;

namespace Restaurant.Web.Services;

/// <summary>
/// Kiracı başına kota kullanımını (tenant quota usage) döner. Bu, host'un kiracılar için kota limitlerini ve mevcut kullanım durumunu izlemesine olanak tanır.
/// </summary>
public interface ITenantQuotaUsageAppService : IApplicationService
{
    Task<List<TenantQuotaUsageDto>> GetListAsync();
}
