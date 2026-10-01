using System.Threading.Tasks;
using Restaurant.Products.Dtos;
using Volo.Abp.Application.Services;

namespace Restaurant.Products.Services
{
    /// <summary>
    /// Ürün modülüne ait ayarları yönetmek için kullanılan uygulama servis arayüzü.
    /// </summary>
    public interface IProductSettingsAppService : IApplicationService
    {
        Task<ProductSettingsDto> GetAsync();

        Task UpdateAsync(UpdateProductSettingsDto input);
    }
}
