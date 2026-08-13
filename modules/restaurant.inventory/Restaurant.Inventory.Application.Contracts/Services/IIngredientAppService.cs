using Restaurant.Inventory.Dtos;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Application.Services;

namespace Restaurant.Inventory.Services
{
    public interface IIngredientAppService : IApplicationService
    {
        Task<IngredientDto> GetAsync(Guid id);

        Task<PagedResultDto<IngredientDto>> GetListAsync(GetIngredientListDto input);

        Task<List<IngredientLookupDto>> GetLookupAsync();

        /// <summary>
        /// Ambient şubede kritik seviyenin (ReorderPoint) altındaki ingredient'leri, önerilen
        /// sipariş miktarı ve tercih edilen tedarikçi bilgisiyle birlikte döner.
        /// </summary>
        Task<List<LowStockIngredientDto>> GetLowStockListAsync();

        /// <summary>
        /// Tenant geneli ingredient tanımlarını (şube stok/aktiflik durumundan bağımsız) döner.
        /// Reçete gibi tenant geneli ekranların ingredient seçicisinde kullanılır.
        /// </summary>
        Task<List<IngredientDefinitionLookupDto>> GetDefinitionLookupAsync();

        /// <summary>
        /// bkz. REST-176 - ambient şubede SKT'si InventorySettings.ExpirationWarningDays gün
        /// içinde olan (veya zaten geçmiş) partiler. withinDays verilirse ayar yerine bu değer
        /// kullanılır.
        /// </summary>
        Task<List<ExpiringBatchDto>> GetExpiringBatchesAsync(int? withinDays = null);

        Task<IngredientDto> CreateAsync(CreateIngredientDto input);

        Task<IngredientDto> UpdateAsync(Guid id, UpdateIngredientDto input);

        Task DeleteAsync(Guid id);

        Task<IngredientDto> ActivateAsync(Guid id);

        Task<IngredientDto> DeactivateAsync(Guid id);

        Task<IngredientDto> AddUnitConversionAsync(Guid id, CreateIngredientUnitConversionDto input);

        Task<IngredientDto> RemoveUnitConversionAsync(Guid id, string unitCode);
    }
}
