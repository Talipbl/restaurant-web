using Restaurant.Recipes.Dtos;
using System;
using System.Collections.Generic;
using System.Text;
using System.Threading.Tasks;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Application.Services;

namespace Restaurant.Recipes.Services
{
    public interface IRecipeAppService : IApplicationService
    {
        Task<RecipeDto> GetAsync(Guid id);

        Task<PagedResultDto<RecipeDto>> GetListAsync(GetRecipeListDto input);

        Task<RecipeDto> CreateAsync(CreateRecipeDto input);

        Task<RecipeDto> UpdateAsync(Guid id, UpdateRecipeDto input);

        Task DeleteAsync(Guid id);

        Task<RecipeDto> ActivateAsync(Guid id);

        Task<RecipeDto> DeactivateAsync(Guid id);

        /// <summary>
        /// Reçete maliyetini hesapla ve döndür
        /// </summary>
        Task<RecipeCostDto> CalculateCostAsync(Guid id);

        /// <summary>
        /// Reçete maliyetini hesapla ve Product'a kaydet
        /// </summary>
        Task UpdateProductCostFromRecipeAsync(Guid recipeId);
    }
}
