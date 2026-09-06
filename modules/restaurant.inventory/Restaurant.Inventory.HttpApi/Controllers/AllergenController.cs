using Microsoft.AspNetCore.Mvc;
using Restaurant.Inventory.Dtos.AllergenDtos;
using Restaurant.Inventory.Services;
using System;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.AspNetCore.Mvc;

namespace Restaurant.Inventory.Controllers
{
    /// <summary>
    /// Ürünlerin alerjen, besin değeri ve çapraz bulaşma bilgilerini yöneten HTTP uç noktaları.
    /// </summary>
    [Area(InventoryRemoteServiceConsts.ModuleName)]
    [RemoteService(Name = InventoryRemoteServiceConsts.RemoteServiceName)]
    [Route("api/inventory/allergens")]
    public class AllergenController : AbpControllerBase
    {
        private readonly IAllergenAppService _allergenAppService;

        public AllergenController(IAllergenAppService allergenAppService)
        {
            _allergenAppService = allergenAppService;
        }

        /// <summary>bkz. REST-179 - ambient şubede ürünün türetilen ∪ elle eklenen alerjen/nutrisyon bilgisi.</summary>
        [HttpGet("products/{productId}")]
        public async Task<ProductAllergenInfoDto> GetProductAllergenInfoAsync(Guid productId)
        {
            return await _allergenAppService.GetProductAllergenInfoAsync(productId);
        }

        /// <summary>bkz. REST-179 - ambient şubede ürüne elle eklenen alerjen/çapraz bulaşma uyarısını günceller.</summary>
        [HttpPut("products/{productId}/manual-info")]
        public async Task UpdateManualAllergenInfoAsync(Guid productId, [FromBody] UpdateManualAllergenInfoDto input)
        {
            await _allergenAppService.UpdateManualAllergenInfoAsync(productId, input);
        }
    }
}
