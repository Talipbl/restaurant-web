using Microsoft.AspNetCore.Authorization;
using Restaurant.Inventory.Dtos;
using Restaurant.Inventory.Entities;
using Restaurant.Inventory.Permissions;
using Restaurant.Inventory.Repositories;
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
        private readonly IStockTransactionRepository _stockTransactionRepository;
        private readonly IRepository<Ingredient, Guid> _ingredientRepository;
        private readonly IRepository<IngredientDefinition, Guid> _definitionRepository;
        private readonly InventoryManager _inventoryManager;

        public StockTransactionAppService(
            IStockTransactionRepository stockTransactionRepository,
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
            StockTransactionType? type = input.Type.HasValue ? (StockTransactionType)input.Type.Value : null;

            var totalCount = await _stockTransactionRepository.GetCountAsync(
                ingredientId: input.IngredientId,
                type: type,
                startDate: input.StartDate,
                endDate: input.EndDate);

            var transactions = await _stockTransactionRepository.GetListAsync(
                ingredientId: input.IngredientId,
                type: type,
                startDate: input.StartDate,
                endDate: input.EndDate,
                skipCount: input.SkipCount,
                maxResultCount: input.MaxResultCount);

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
                throw new BusinessException(InventoryErrorCodes.InvalidTransactionType);
            }

            if (input.Quantity == 0)
            {
                throw new BusinessException(InventoryErrorCodes.QuantityCannotBeZero);
            }

            var type = (StockTransactionType)input.Type;

            // Malzeme seçimi tenant geneli tanım üzerinden yapılıyor; o anki şubede bu tanım için
            // henüz stok kaydı yoksa burada otomatik açılıyor (bkz. Madde 4).
            var ingredient = await _inventoryManager.GetOrCreateIngredientAsync(input.IngredientDefinitionId);

            StockTransaction transaction;

            switch (type)
            {
                case StockTransactionType.Purchase:
                case StockTransactionType.Return:
                    if (input.Quantity < 0)
                    {
                        throw new BusinessException(InventoryErrorCodes.QuantityMustBePositive);
                    }

                    transaction = await _inventoryManager.AddStockAsync(
                        ingredient.Id,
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
                        throw new BusinessException(InventoryErrorCodes.QuantityMustBePositive);
                    }

                    transaction = await _inventoryManager.ConsumeStockAsync(
                        ingredient.Id,
                        input.Quantity,
                        input.UnitCode,
                        type,
                        input.ReferenceNumber,
                        input.Notes);
                    break;

                case StockTransactionType.Adjustment:
                    transaction = input.Quantity > 0
                        ? await _inventoryManager.AddStockAsync(
                            ingredient.Id,
                            input.Quantity,
                            input.UnitCode,
                            type,
                            null,
                            input.ReferenceNumber,
                            input.Notes)
                        : await _inventoryManager.ConsumeStockAsync(
                            ingredient.Id,
                            Math.Abs(input.Quantity),
                            input.UnitCode,
                            type,
                            input.ReferenceNumber,
                            input.Notes);
                    break;

                case StockTransactionType.Transfer:
                    // REST-170: Serbest tek yönlü transfer fişi BİLEREK reddediliyor - karşı taraf
                    // hareketsiz kalan bir çıkış/giriş oluşurdu, tam da REST-147'nin StockTransfer
                    // belgesiyle çözdüğü sorun. Transfer hareketleri yalnızca StockTransferAppService
                    // (bkz. REST-172, Send/Receive) üzerinden, birbirine belge/transfer numarasıyla
                    // bağlı ÇİFT hareket olarak oluşur.
                    throw new BusinessException(InventoryErrorCodes.InvalidTransactionType);

                default:
                    throw new BusinessException(InventoryErrorCodes.InvalidTransactionType);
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
