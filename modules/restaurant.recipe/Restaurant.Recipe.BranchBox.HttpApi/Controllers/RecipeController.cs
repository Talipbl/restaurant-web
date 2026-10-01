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
    /// <summary>
    /// Reçetelerin, sürümlerinin ve maliyetlerinin OKUNMASI — kutuya aktarılan geçmişin yerel ekranlarda görüntülenmesi
    /// için. Yazma fiilleri <c>RecipeAdminController</c>'dadır ve yalnız bulut
    /// host'unda yayınlanır (bkz. REST-325).
    ///
    /// <para>
    /// Reçete bulut otoritesindedir. Kutuda değiştirilseydi aynı satışın tüketim
    /// hesabı iki tarafta farklı çıkar ve replay karşılaştırması o satışı
    /// <c>ReplayResultMismatch</c> ile kalıcı olarak reddederdi.
    /// </para>
    /// </summary>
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
        /// Calculate recipe cost (detailed breakdown)
        /// </summary>
        [HttpGet("{id}/cost")]
        public async Task<RecipeCostDto> CalculateCostAsync(Guid id)
        {
            return await _recipeAppService.CalculateCostAsync(id);
        }

        /// <summary>bkz. REST-177 - reçetenin kapanmış versiyonlarının geçmişi, en yeni önce.</summary>
        [HttpGet("{id}/versions")]
        public async Task<List<RecipeVersionSummaryDto>> GetVersionListAsync(Guid id)
        {
            return await _recipeAppService.GetVersionListAsync(id);
        }

        /// <summary>bkz. REST-177 - verilen tarihte geçerli olan reçete içeriği (canlı ya da kapanmış bir versiyon).</summary>
        [HttpGet("{id}/versions/at-date")]
        public async Task<RecipeVersionDetailDto> GetVersionAtDateAsync(Guid id, [FromQuery] DateTime asOf)
        {
            return await _recipeAppService.GetVersionAtDateAsync(id, asOf);
        }
    }
}
