using System.Collections.Generic;
using System.Threading.Tasks;
using Restaurant.Web.Services.Dtos;
using Volo.Abp.Application.Services;

namespace Restaurant.Web.Services;

/// <summary>
/// Host'un TÜM kiracılarda hangi modüllerin (Inventory / Procurement / Order / Recipe) açık
/// olduğunu tek listede görmesi. ITenantQuotaUsageAppService İLE AYNI gerekçeyle Shared modülünde
/// DEĞİL, Restaurant.Web'dedir: kiracılar arası enumerate etmek bir host/altyapı işidir.
/// </summary>
public interface IHostModuleAdoptionAppService : IApplicationService
{
    Task<List<TenantModuleAdoptionDto>> GetListAsync();
}
