using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Restaurant.Inventory.Entities;
using Volo.Abp.Domain.Repositories;

namespace Restaurant.Inventory.Repositories
{
    public interface IIngredientCostHistoryRepository : IRepository<IngredientCostHistory, Guid>
    {
        /// <summary>
        /// bkz. REST-178 - "en çok zamlanan malzemeler" ve tek malzeme drill-down raporları için:
        /// verilen tarih aralığında (CreationTime bazlı) oluşmuş tüm kayıtlar, tanım(lar)a göre
        /// filtrelenebilir (null = tüm tanımlar), tarihe göre ARTAN sıralı (ilk/son değeri bulmak
        /// için - bkz. CostReportAppService.GetMostInflatedIngredientsAsync).
        /// </summary>
        Task<List<IngredientCostHistory>> GetListAsync(
            Guid organizationUnitId,
            DateTime fromDate,
            DateTime toDate,
            Guid? ingredientDefinitionId = null,
            CancellationToken cancellationToken = default);
    }
}
