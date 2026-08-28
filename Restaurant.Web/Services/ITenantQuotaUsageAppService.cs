using System.Collections.Generic;
using System.Threading.Tasks;
using Restaurant.Web.Services.Dtos;
using Volo.Abp.Application.Services;

namespace Restaurant.Web.Services;

/// <summary>
/// Host tarafından yönetilen kiracıların kota kullanımını almak için kullanılan uygulama hizmeti arayüzü.
/// </summary>
public interface ITenantQuotaUsageAppService : IApplicationService
{
    Task<List<TenantQuotaUsageDto>> GetListAsync();
}
