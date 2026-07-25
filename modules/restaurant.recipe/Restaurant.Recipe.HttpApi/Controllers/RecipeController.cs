using Microsoft.AspNetCore.Mvc;
using Restaurant.Recipes.Dtos;
using Restaurant.Recipes.Services;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.Application.Dtos;
using Volo.Abp.AspNetCore.Mvc;

namespace Restaurant.Recipes.Controllers
{
    [Area(RecipeRemoteServiceConsts.ModuleName)]
    [RemoteService(Name = RecipeRemoteServiceConsts.RemoteServiceName)]
    [Route("api/recipes")]
    public class RecipeController : AbpControllerBase
    {
        private readonly IRecipeAppService _recipeAppService;
        
        public RecipeController(IRecipeAppService recipeAppService)
        {
            _recipeAppService = recipeAppService;
        }
        
        /// <summary>
        /// Get recipe by ID
        /// </summary>
        [HttpGet("{id}")]
        public async Task<RecipeDto> GetAsync(Guid id)
        {
            return await _recipeAppService.GetAsync(id);
        }
        
        /// <summary>
        /// Get recipe list with filtering and paging
        /// </summary>
        [HttpGet]
        public async Task<PagedResultDto<RecipeDto>> GetListAsync([FromQuery] GetRecipeListDto input)
        {
            return await _recipeAppService.GetListAsync(input);
        }
        
        /// <summary>
        /// Create new recipe
        /// </summary>
        [HttpPost]
        public async Task<RecipeDto> CreateAsync([FromBody] CreateRecipeDto input)
        {
            return await _recipeAppService.CreateAsync(input);
        }
        
        /// <summary>
        /// Update existing recipe
        /// </summary>
        [HttpPut("{id}")]
        public async Task<RecipeDto> UpdateAsync(Guid id, [FromBody] UpdateRecipeDto input)
        {
            return await _recipeAppService.UpdateAsync(id, input);
        }
        
        /// <summary>
        /// Delete recipe
        /// </summary>
        [HttpDelete("{id}")]
        public async Task DeleteAsync(Guid id)
        {
            await _recipeAppService.DeleteAsync(id);
        }
        
        /// <summary>
        /// Activate recipe
        /// </summary>
        [HttpPost("{id}/activate")]
        public async Task<RecipeDto> ActivateAsync(Guid id)
        {
            return await _recipeAppService.ActivateAsync(id);
        }
        
        /// <summary>
        /// Deactivate recipe
        /// </summary>
        [HttpPost("{id}/deactivate")]
        public async Task<RecipeDto> DeactivateAsync(Guid id)
        {
            return await _recipeAppService.DeactivateAsync(id);
        }
        
        /// <summary>
        /// Calculate recipe cost (detailed breakdown)
        /// </summary>
        [HttpGet("{id}/cost")]
        public async Task<RecipeCostDto> CalculateCostAsync(Guid id)
        {
            return await _recipeAppService.CalculateCostAsync(id);
        }
        
        /// <summary>
        /// Calculate recipe cost and update product cost
        /// </summary>
        [HttpPost("{id}/update-product-cost")]
        public async Task UpdateProductCostFromRecipeAsync(Guid id)
        {
            await _recipeAppService.UpdateProductCostFromRecipeAsync(id);
        }

        /// <summary>
        /// Reçetenin atandığı şube listesini günceller (boş liste = tenant geneli)
        /// </summary>
        [HttpPut("{id}/organization-units")]
        public async Task<RecipeDto> SetOrganizationUnitsAsync(Guid id, [FromBody] List<Guid> organizationUnitIds)
        {
            return await _recipeAppService.SetOrganizationUnitsAsync(id, organizationUnitIds);
        }
    }
}
