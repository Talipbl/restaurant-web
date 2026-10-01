using Restaurant.Shared.Samples.Dtos;
using System.Threading.Tasks;
using Volo.Abp.Application.Services;

namespace Restaurant.Shared.Samples
{
    public interface IOrganizationUnitContextAppService : IApplicationService
    {
        Task<OrganizationUnitContextDto> GetAsync();
        Task SetCurrentOrganizationUnitAsync(SetCurrentOrganizationUnitDto input);
        Task ClearCurrentOrganizationUnitAsync();
    }
}
