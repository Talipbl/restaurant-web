using Microsoft.AspNetCore.Authorization;
using Restaurant.Inventory.Dtos.CostReportDtos;
using Restaurant.Inventory.Permissions;
using Restaurant.Inventory.Repositories;
using Restaurant.Shared.Data;
using Restaurant.Shared.Organizations;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Volo.Abp.Application.Services;

namespace Restaurant.Inventory.Services
{
    /// <summary>bkz. REST-178 - malzeme maliyet geçmişi ve trend raporlama.</summary>
    [Authorize(Policy = InventoryPermissions.CostReports.View)]
    public class CostReportAppService : ApplicationService, ICostReportAppService
    {
        private readonly IIngredientCostHistoryRepository _ingredientCostHistoryRepository;
        private readonly IIngredientDefinitionRepository _definitionRepository;
        private readonly ICurrentOrganizationUnit _currentOu;

        public CostReportAppService(
            IIngredientCostHistoryRepository ingredientCostHistoryRepository,
            IIngredientDefinitionRepository definitionRepository,
            ICurrentOrganizationUnit currentOu)
        {
            _ingredientCostHistoryRepository = ingredientCostHistoryRepository;
            _definitionRepository = definitionRepository;
            _currentOu = currentOu;
        }

        public async Task<List<InflatedIngredientDto>> GetMostInflatedIngredientsAsync(GetCostTrendDto input)
        {
            var organizationUnitId = OrganizationUnitContextGuard.GetRequiredCurrentOrganizationUnitId(_currentOu);

            // bkz. IIngredientCostHistoryRepository.GetListAsync - tarihe göre ARTAN sıralı döner,
            // bu yüzden her grubun ilk satırı en eski, son satırı en yeni değişikliktir.
            var history = await _ingredientCostHistoryRepository.GetListAsync(organizationUnitId, input.FromDate, input.ToDate);

            if (history.Count == 0)
            {
                return new List<InflatedIngredientDto>();
            }

            var definitionIds = history.Select(h => h.IngredientDefinitionId).Distinct().ToList();
            var definitions = (await _definitionRepository.GetListAsync(d => definitionIds.Contains(d.Id))).ToDictionary(d => d.Id);

            var result = history
                .GroupBy(h => h.IngredientDefinitionId)
                .Select(g =>
                {
                    var ordered = g.OrderBy(h => h.CreationTime).ToList();
                    var oldest = ordered.First();
                    var latest = ordered.Last();
                    var definition = definitions.GetValueOrDefault(g.Key);
                    var delta = latest.NewUnitCost - oldest.OldUnitCost;

                    return new InflatedIngredientDto
                    {
                        IngredientDefinitionId = g.Key,
                        IngredientName = definition?.Name ?? string.Empty,
                        IngredientCode = definition?.Code ?? string.Empty,
                        Currency = latest.Currency,
                        OldestCost = oldest.OldUnitCost,
                        LatestCost = latest.NewUnitCost,
                        Delta = delta,
                        PercentageChange = oldest.OldUnitCost != 0 ? delta / oldest.OldUnitCost * 100 : (decimal?)null,
                        ChangeCount = ordered.Count
                    };
                })
                .OrderByDescending(x => x.PercentageChange ?? decimal.MinValue)
                .ToList();

            return result;
        }

        public async Task<List<IngredientCostHistoryDto>> GetIngredientCostHistoryAsync(Guid ingredientDefinitionId, GetCostTrendDto input)
        {
            var organizationUnitId = OrganizationUnitContextGuard.GetRequiredCurrentOrganizationUnitId(_currentOu);

            var history = await _ingredientCostHistoryRepository.GetListAsync(
                organizationUnitId, input.FromDate, input.ToDate, ingredientDefinitionId);

            return history.Select(h => new IngredientCostHistoryDto
            {
                ChangedAt = h.CreationTime,
                OldUnitCost = h.OldUnitCost,
                NewUnitCost = h.NewUnitCost,
                Currency = h.Currency,
                ReferenceNumber = h.ReferenceNumber,
                TransactionType = h.TransactionType?.ToString()
            }).ToList();
        }
    }
}
