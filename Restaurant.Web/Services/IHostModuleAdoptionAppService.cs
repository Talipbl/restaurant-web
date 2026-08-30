using System.Collections.Generic;
using System.Threading.Tasks;
using Restaurant.Web.Services.Dtos;
using Volo.Abp.Application.Services;

namespace Restaurant.Web.Services;

/// <summary>
/// Host'un modül kullanımını raporlayan servis.
/// </summary>
public interface IHostModuleAdoptionAppService : IApplicationService
{
    Task<List<TenantModuleAdoptionDto>> GetListAsync();
}
