using Restaurant.Inventory.Dtos.CostReportDtos;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Volo.Abp.Application.Services;

namespace Restaurant.Inventory.Services
{
    /// <summary>bkz. REST-178 - malzeme maliyet geçmişi ve trend raporlama.</summary>
    public interface ICostReportAppService : IApplicationService
    {
        /// <summary>
        /// Ambient şubede, verilen tarih aralığında en çok zamlanan (yüzdesel artışa göre azalan
        /// sıralı) malzemeler listesi.
        /// </summary>
        Task<List<InflatedIngredientDto>> GetMostInflatedIngredientsAsync(GetCostTrendDto input);

        /// <summary>Ambient şubede, tek bir malzemenin verilen tarih aralığındaki maliyet geçmişi (tarihe göre artan sıralı).</summary>
        Task<List<IngredientCostHistoryDto>> GetIngredientCostHistoryAsync(Guid ingredientDefinitionId, GetCostTrendDto input);
    }
}
