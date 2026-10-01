using Microsoft.AspNetCore.Mvc;
using Restaurant.Inventory.Dtos.CostReportDtos;
using Restaurant.Inventory.Services;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.AspNetCore.Mvc;

namespace Restaurant.Inventory.Controllers
{
    /// <summary>
    /// Malzeme maliyet trendleri, fiyat artışları ve maliyet geçmişi raporlama HTTP uç noktaları.
    /// </summary>
    [Area(InventoryRemoteServiceConsts.ModuleName)]
    [RemoteService(Name = InventoryRemoteServiceConsts.RemoteServiceName)]
    [Route("api/inventory/cost-reports")]
    public class CostReportController : AbpControllerBase
    {
        private readonly ICostReportAppService _costReportAppService;

        public CostReportController(ICostReportAppService costReportAppService)
        {
            _costReportAppService = costReportAppService;
        }

        /// <summary>bkz. REST-178 - ambient şubede en çok zamlanan malzemeler.</summary>
        [HttpGet("most-inflated-ingredients")]
        public async Task<List<InflatedIngredientDto>> GetMostInflatedIngredientsAsync([FromQuery] GetCostTrendDto input)
        {
            return await _costReportAppService.GetMostInflatedIngredientsAsync(input);
        }

        /// <summary>bkz. REST-178 - tek bir malzemenin maliyet geçmişi.</summary>
        [HttpGet("ingredients/{ingredientDefinitionId}/history")]
        public async Task<List<IngredientCostHistoryDto>> GetIngredientCostHistoryAsync(
            Guid ingredientDefinitionId, [FromQuery] GetCostTrendDto input)
        {
            return await _costReportAppService.GetIngredientCostHistoryAsync(ingredientDefinitionId, input);
        }
    }
}
