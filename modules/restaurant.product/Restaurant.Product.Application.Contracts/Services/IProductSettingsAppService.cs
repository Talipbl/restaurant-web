using System.Threading.Tasks;
using Restaurant.Products.Dtos;
using Volo.Abp.Application.Services;

namespace Restaurant.Products.Services
{
    public interface IProductSettingsAppService : IApplicationService
    {
        Task<ProductSettingsDto> GetAsync();

        Task UpdateAsync(UpdateProductSettingsDto input);
    }
}
