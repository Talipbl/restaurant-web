using Restaurant.Inventory.DTOs;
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

        Task<IngredientDto> CreateAsync(CreateIngredientDto input);

        Task<IngredientDto> UpdateAsync(Guid id, UpdateIngredientDto input);

        Task DeleteAsync(Guid id);

        Task<IngredientDto> ActivateAsync(Guid id);

        Task<IngredientDto> DeactivateAsync(Guid id);

        Task<IngredientDto> AddUnitConversionAsync(Guid id, CreateIngredientUnitConversionDto input);

        Task<IngredientDto> RemoveUnitConversionAsync(Guid id, string unitCode);
    }
}
