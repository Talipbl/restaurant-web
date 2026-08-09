using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Restaurant.Inventory.Dtos.ProductionOrderDtos;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Application.Services;

namespace Restaurant.Inventory.Services
{
    public interface IProductionOrderAppService : IApplicationService
    {
        Task<ProductionOrderDto> GetAsync(Guid id);

        Task<PagedResultDto<ProductionOrderDto>> GetListAsync(GetProductionOrderListDto input);

        /// <summary>O anki şubede üretilebilecek (OutputIngredientDefinitionId dolu) reçeteler - seçim dropdown'ı için.</summary>
        Task<List<ProducibleRecipeDto>> GetProducibleRecipesAsync();

        /// <summary>Üretimi onaylamadan önce bileşen ihtiyacını/tahmini maliyeti hesaplar - stok DEĞİŞTİRİLMEZ.</summary>
        Task<List<ProductionRequirementDto>> PreviewAsync(PreviewProductionOrderDto input);

        Task<ProductionOrderDto> CreateAsync(CreateProductionOrderDto input);
    }
}
