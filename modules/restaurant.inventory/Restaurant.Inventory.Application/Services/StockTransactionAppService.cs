using Microsoft.AspNetCore.Authorization;
using Restaurant.Inventory.DTOs;
using Restaurant.Inventory.Entities;
using Restaurant.Inventory.Permissions;
using Restaurant.Shared.Data;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Application.Services;
using Volo.Abp.Domain.Repositories;

namespace Restaurant.Inventory.Services
{
    public class StockTransactionAppService : AppService, IStockTransactionAppService
    {
        private readonly IRepository<StockTransaction, Guid> _stockTransactionRepository;
        private readonly IRepository<Ingredient, Guid> _ingredientRepository;
        private readonly IRepository<IngredientDefinition, Guid> _definitionRepository;
        private readonly InventoryManager _inventoryManager;

        public StockTransactionAppService(
            IRepository<StockTransaction, Guid> stockTransactionRepository,
            IRepository<Ingredient, Guid> ingredientRepository,
            IRepository<IngredientDefinition, Guid> definitionRepository,
            InventoryManager inventoryManager)
        {
            _stockTransactionRepository = stockTransactionRepository;
            _ingredientRepository = ingredientRepository;
            _definitionRepository = definitionRepository;
            _inventoryManager = inventoryManager;
        }

        public async Task<PagedResultDto<StockTransactionDto>> GetListAsync(GetStockTransactionListDto input)
        {
            var query = await _stockTransactionRepository.GetQueryableAsync();

            if (input.IngredientId.HasValue)
            {
                query = query.Where(t => t.IngredientId == input.IngredientId.Value);
            }

            if (input.Type.HasValue)
            {
                var type = (StockTransactionType)input.Type.Value;
                query = query.Where(t => t.Type == type);
            }

            if (input.StartDate.HasValue)
            {
                query = query.Where(t => t.CreationTime >= input.StartDate.Value);
            }

            if (input.EndDate.HasValue)
            {
                query = query.Where(t => t.CreationTime <= input.EndDate.Value);
            }

            var totalCount = query.Count();

            query = query.OrderByDescending(t => t.CreationTime);

            query = query.Skip(input.SkipCount).Take(input.MaxResultCount);

            var transactions = query.ToList();

            var ingredientIds = transactions.Select(t => t.IngredientId).Distinct().ToList();
            var ingredientNames = await GetIngredientNamesAsync(ingredientIds);

            var dtos = transactions.Select(t => MapToDto(t, ingredientNames)).ToList();

            return new PagedResultDto<StockTransactionDto>(totalCount, dtos);
        }

        [Authorize(Policy = InventoryPermissions.StockTransactions.Create)]
        public async Task<StockTransactionDto> CreateAsync(CreateStockTransactionDto input)
        {
            if (!Enum.IsDefined(typeof(StockTransactionType), input.Type))
            {
                throw new BusinessException("Inventory:InvalidTransactionType");
            }

            if (input.Quantity == 0)
            {
                throw new BusinessException("Inventory:QuantityCannotBeZero");
            }

            var type = (StockTransactionType)input.Type;

            StockTransaction transaction;

            switch (type)
            {
                case StockTransactionType.Purchase:
                case StockTransactionType.Return:
                    if (input.Quantity < 0)
                    {
                        throw new BusinessException("Inventory:QuantityMustBePositive");
                    }

                    transaction = await _inventoryManager.AddStockAsync(
                        input.IngredientId,
                        input.Quantity,
                        input.UnitCode,
                        type,
                        input.UnitCost,
                        input.ReferenceNumber,
                        input.Notes);
                    break;

                case StockTransactionType.Sale:
                case StockTransactionType.Waste:
                    if (input.Quantity < 0)
                    {
                        throw new BusinessException("Inventory:QuantityMustBePositive");
                    }

                    transaction = await _inventoryManager.ConsumeStockAsync(
                        input.IngredientId,
                        input.Quantity,
                        input.UnitCode,
                        type,
                        input.ReferenceNumber,
                        input.Notes);
                    break;

                case StockTransactionType.Adjustment:
                    transaction = input.Quantity > 0
                        ? await _inventoryManager.AddStockAsync(
                            input.IngredientId,
                            input.Quantity,
                            input.UnitCode,
                            type,
                            null,
                            input.ReferenceNumber,
                            input.Notes)
                        : await _inventoryManager.ConsumeStockAsync(
                            input.IngredientId,
                            Math.Abs(input.Quantity),
                            input.UnitCode,
                            type,
                            input.ReferenceNumber,
                            input.Notes);
                    break;

                default:
                    throw new BusinessException("Inventory:InvalidTransactionType");
            }

            var ingredientNames = await GetIngredientNamesAsync(new List<Guid> { transaction.IngredientId });

            return MapToDto(transaction, ingredientNames);
        }

        private async Task<Dictionary<Guid, string>> GetIngredientNamesAsync(List<Guid> ingredientIds)
        {
            var ingredients = await _ingredientRepository.GetListAsync(i => ingredientIds.Contains(i.Id));

            var definitionIds = ingredients.Select(i => i.IngredientDefinitionId).Distinct().ToList();
            var definitions = await _definitionRepository.GetListAsync(d => definitionIds.Contains(d.Id));
            var definitionNames = definitions.ToDictionary(d => d.Id, d => d.Name);

            return ingredients.ToDictionary(i => i.Id, i => definitionNames.GetValueOrDefault(i.IngredientDefinitionId));
        }

        private static StockTransactionDto MapToDto(StockTransaction transaction, Dictionary<Guid, string> ingredientNames)
        {
            ingredientNames.TryGetValue(transaction.IngredientId, out var ingredientName);

            return new StockTransactionDto
            {
                Id = transaction.Id,
                IngredientId = transaction.IngredientId,
                IngredientName = ingredientName,
                Quantity = transaction.Quantity,
                Type = (int)transaction.Type,
                ReferenceNumber = transaction.ReferenceNumber,
                Notes = transaction.Notes,
                UnitCost = transaction.UnitCost,
                CreationTime = transaction.CreationTime
            };
        }
    }
}
