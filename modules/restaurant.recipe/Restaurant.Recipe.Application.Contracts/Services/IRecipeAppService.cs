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

        /// <summary>
        /// Reçetenin atandığı şube listesini verilen listeyle birebir eşleşecek şekilde günceller.
        /// Boş liste = tenant geneli. RecipePermissions.Recipes.CreateForAllOrganizationUnits
        /// yetkisi gerektirir - bkz. RecipeAppService.SetOrganizationUnitsAsync.
        /// </summary>
        Task<RecipeDto> SetOrganizationUnitsAsync(Guid id, List<Guid> organizationUnitIds);

        /// <summary>bkz. REST-177 - bir reçetenin KAPANMIŞ versiyonlarının geçmişi, en yeni önce.</summary>
        Task<List<RecipeVersionSummaryDto>> GetVersionListAsync(Guid id);

        /// <summary>bkz. REST-177 kabul kriteri #3 - verilen tarihte geçerli olan reçete içeriği (canlı ya da kapanmış bir versiyon).</summary>
        Task<RecipeVersionDetailDto> GetVersionAtDateAsync(Guid id, DateTime asOf);

        /// <summary>bkz. REST-177 kabul kriteri #4 - iki versiyon (veya versiyon + canlı, null=canlı) arasındaki eklenen/çıkarılan/değişen kalemler ve maliyet farkı.</summary>
        Task<RecipeVersionCompareDto> CompareVersionsAsync(Guid id, CompareRecipeVersionsDto input);
    }
}
