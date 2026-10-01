using Restaurant.Inventory.Dtos.AllergenDtos;
using System;
using System.Threading.Tasks;
using Volo.Abp.Application.Services;

namespace Restaurant.Inventory.Services
{
    /// <summary>Ürün alerjen/nutrisyon bilgisi</summary>
    public interface IAllergenAppService : IApplicationService
    {
        /// <summary>Ambient şubede ürünün türetilen ∪ elle eklenen alerjen/nutrisyon bilgisi.</summary>
        Task<ProductAllergenInfoDto> GetProductAllergenInfoAsync(Guid productId);

        /// <summary>Ambient şubede ürüne elle eklenen alerjen/çapraz bulaşma uyarısını günceller - türetilen kısmı ETKİLEMEZ/EZMEZ.</summary>
        Task UpdateManualAllergenInfoAsync(Guid productId, UpdateManualAllergenInfoDto input);
    }
}
