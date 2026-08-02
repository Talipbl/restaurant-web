using System.Threading.Tasks;
using Restaurant.Inventory.Dtos;
using Volo.Abp.Application.Services;

namespace Restaurant.Inventory.Services
{
    public interface IInventorySettingsAppService : IApplicationService
    {
        Task<InventorySettingsDto> GetAsync();

        Task UpdateAsync(UpdateInventorySettingsDto input);
    }
}
