using Restaurant.Inventory.Entities;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Domain.Services;
using Volo.Abp.Guids;

namespace Restaurant.Inventory.Services
{
    /// <summary>
    /// Stok yönetimi domain service
    /// </summary>
    public class InventoryManager : DomainService
    {
        private readonly IRepository<Ingredient, Guid> _ingredientRepository;
        private readonly IRepository<IngredientDefinition, Guid> _definitionRepository;
        private readonly IRepository<StockTransaction, Guid> _stockTransactionRepository;

        public InventoryManager(
            IRepository<Ingredient, Guid> ingredientRepository,
            IRepository<IngredientDefinition, Guid> definitionRepository,
            IRepository<StockTransaction, Guid> stockTransactionRepository)
        {
            _ingredientRepository = ingredientRepository;
            _definitionRepository = definitionRepository;
            _stockTransactionRepository = stockTransactionRepository;
        }

        /// <summary>
        /// Tek bir ingredient için stok yeterliliğini kontrol et
        /// </summary>
        /// <param name="ingredientId">Ingredient (stok) ID</param>
        /// <param name="requiredQuantity">Gerekli miktar</param>
        /// <param name="unitCode">Birim kodu (örn: "kg", "g")</param>
        /// <returns>Stok yeterli mi?</returns>
        public async Task<bool> IsStockAvailableAsync(
            Guid ingredientId,
            decimal requiredQuantity,
            string unitCode)
        {
            var ingredient = await _ingredientRepository.GetAsync(ingredientId);
            var definition = await _definitionRepository.GetAsync(ingredient.IngredientDefinitionId);

            // Birim dönüşümü (BaseUnit'e çevir)
            var requiredInBaseUnit = definition.ConvertToBaseUnit(requiredQuantity, unitCode);

            return ingredient.CurrentStock >= requiredInBaseUnit;
        }

        /// <summary>
        /// Toplu ingredient stok kontrolü (reçete veya sipariş için)
        /// </summary>
        /// <param name="requirements">IngredientId (stok) -> (Quantity, UnitCode) map</param>
        /// <returns>Her ingredient için yeterlilik durumu</returns>
        public async Task<Dictionary<Guid, StockAvailabilityResult>> CheckStockAvailabilityAsync(
            Dictionary<Guid, (decimal Quantity, string UnitCode)> requirements)
        {
            var ingredientIds = requirements.Keys.ToList();
            var ingredients = await _ingredientRepository.GetListAsync(i => ingredientIds.Contains(i.Id));

            var definitionIds = ingredients.Select(i => i.IngredientDefinitionId).Distinct().ToList();
            var definitions = await _definitionRepository.GetListAsync(d => definitionIds.Contains(d.Id));
            var definitionDict = definitions.ToDictionary(d => d.Id);

            var result = new Dictionary<Guid, StockAvailabilityResult>();

            foreach (var (ingredientId, (quantity, unitCode)) in requirements)
            {
                var ingredient = ingredients.FirstOrDefault(i => i.Id == ingredientId);

                if (ingredient == null)
                {
                    result[ingredientId] = new StockAvailabilityResult
                    {
                        IsAvailable = false,
                        Reason = "Ingredient not found",
                        CurrentStock = 0,
                        RequiredStock = quantity
                    };
                    continue;
                }

                var definition = definitionDict[ingredient.IngredientDefinitionId];
                var requiredInBase = definition.ConvertToBaseUnit(quantity, unitCode);
                var isAvailable = ingredient.CurrentStock >= requiredInBase;

                result[ingredientId] = new StockAvailabilityResult
                {
                    IsAvailable = isAvailable,
                    CurrentStock = ingredient.CurrentStock,
                    RequiredStock = requiredInBase,
                    BaseUnitCode = definition.BaseUnit.Code,
                    Reason = isAvailable ? null : "Insufficient stock"
                };
            }

            return result;
        }

        /// <summary>
        /// Stok düşür ve transaction oluştur
        /// </summary>
        /// <param name="ingredientId">Ingredient (stok) ID</param>
        /// <param name="quantity">Miktar (pozitif değer - düşüm için)</param>
        /// <param name="unitCode">Birim kodu</param>
        /// <param name="type">Transaction tipi</param>
        /// <param name="referenceNumber">Referans numara (örn: sipariş no)</param>
        /// <param name="notes">Notlar</param>
        /// <returns>Oluşturulan StockTransaction</returns>
        public async Task<StockTransaction> ConsumeStockAsync(
            Guid ingredientId,
            decimal quantity,
            string unitCode,
            StockTransactionType type,
            string? referenceNumber = null,
            string? notes = null)
        {
            var ingredient = await _ingredientRepository.GetAsync(ingredientId);
            var definition = await _definitionRepository.GetAsync(ingredient.IngredientDefinitionId);

            // Birim dönüşümü
            var quantityInBase = definition.ConvertToBaseUnit(quantity, unitCode);

            // Stok yeterli mi kontrol
            if (ingredient.CurrentStock < quantityInBase)
            {
                throw new BusinessException(
                    code: "Inventory:InsufficientStock",
                    message: $"Insufficient stock for '{definition.Name}'. " +
                             $"Required: {quantityInBase} {definition.BaseUnit.Code}, " +
                             $"Available: {ingredient.CurrentStock} {definition.BaseUnit.Code}"
                );
            }

            // Stok düşür (entity metodu kullan)
            ingredient.AdjustStock(-quantityInBase, notes ?? $"Consumed via {type}");

            // Transaction kaydı oluştur
            var transaction = new StockTransaction(
                GuidGenerator.Create(),
                ingredientId,
                -quantityInBase, // Negatif (çıkış)
                type,
                ingredient.UnitCost,
                ingredient.OrganizationUnitId,
                referenceNumber
            );

            await _stockTransactionRepository.InsertAsync(transaction);

            return transaction;
        }

        /// <summary>
        /// Toplu stok düşümü (sipariş için kullanılır)
        /// Tüm stoklar yeterli değilse HATA verir, hiçbiri düşülmez (transaction garantisi için)
        /// </summary>
        /// <param name="requirements">IngredientId (stok) -> (Quantity, UnitCode) map</param>
        /// <param name="type">Transaction tipi</param>
        /// <param name="referenceNumber">Referans numara</param>
        /// <returns>Oluşturulan transaction listesi</returns>
        public async Task<List<StockTransaction>> ConsumeStockBulkAsync(
            Dictionary<Guid, (decimal Quantity, string UnitCode)> requirements,
            StockTransactionType type,
            string? referenceNumber = null)
        {
            // Önce tüm stokları kontrol et
            var availability = await CheckStockAvailabilityAsync(requirements);

            var insufficientItems = availability
                .Where(x => !x.Value.IsAvailable)
                .Select(x => x.Key)
                .ToList();

            if (insufficientItems.Any())
            {
                var ingredientQuery = await _ingredientRepository.GetQueryableAsync();
                var definitionQuery = await _definitionRepository.GetQueryableAsync();

                var ingredientNames =
                    (from i in ingredientQuery
                     where insufficientItems.Contains(i.Id)
                     join d in definitionQuery on i.IngredientDefinitionId equals d.Id
                     select d.Name)
                    .ToList();

                throw new BusinessException(
                    code: "Inventory:BulkInsufficientStock",
                    message: $"Insufficient stock for: {string.Join(", ", ingredientNames)}"
                );
            }

            // Hepsi yeterliyse düşüm yap
            var transactions = new List<StockTransaction>();

            foreach (var (ingredientId, (quantity, unitCode)) in requirements)
            {
                var transaction = await ConsumeStockAsync(
                    ingredientId,
                    quantity,
                    unitCode,
                    type,
                    referenceNumber,
                    $"Bulk consumption - {referenceNumber}"
                );

                transactions.Add(transaction);
            }

            return transactions;
        }

        /// <summary>
        /// Stok ekle (alış, iade, düzeltme için)
        /// </summary>
        public async Task<StockTransaction> AddStockAsync(
            Guid ingredientId,
            decimal quantity,
            string unitCode,
            StockTransactionType type,
            decimal? unitCost = null,
            string? referenceNumber = null,
            string? notes = null)
        {
            var ingredient = await _ingredientRepository.GetAsync(ingredientId);
            var definition = await _definitionRepository.GetAsync(ingredient.IngredientDefinitionId);

            // Birim dönüşümü
            var quantityInBase = definition.ConvertToBaseUnit(quantity, unitCode);

            // Ağırlıklı ortalama maliyet, stok artırılmadan ÖNCEKİ miktar üzerinden hesaplanmalı;
            // aksi halde quantityInBase hem eski (güncellenmiş) stokta hem de ayrıca eklenen
            // kısımda olmak üzere iki kez sayılır ve yeni birim maliyet olması gerekenden yüksek çıkar.
            var stockBeforeAdd = ingredient.CurrentStock;

            // Stok artır
            ingredient.AdjustStock(quantityInBase, notes ?? $"Added via {type}");

            // Maliyet güncelleme (alış işleminde varsa)
            if (unitCost.HasValue && type == StockTransactionType.Purchase)
            {
                // Basit ortalama maliyet hesabı (ileride FIFO/LIFO eklenebilir)
                var totalValue = (stockBeforeAdd * ingredient.UnitCost) +
                                 (quantityInBase * unitCost.Value);
                var newUnitCost = totalValue / ingredient.CurrentStock;

                ingredient.SetUnitCost(newUnitCost, ingredient.Currency);
            }

            // Transaction kaydı
            var transaction = new StockTransaction(
                GuidGenerator.Create(),
                ingredientId,
                quantityInBase, // Pozitif (giriş)
                type,
                unitCost ?? ingredient.UnitCost,
                ingredient.OrganizationUnitId,
                referenceNumber
            );

            await _stockTransactionRepository.InsertAsync(transaction);

            return transaction;
        }

        /// <summary>
        /// Kritik seviye altındaki ingredient'leri getir
        /// </summary>
        public async Task<List<Ingredient>> GetLowStockIngredientsAsync()
        {
            var ingredients = await _ingredientRepository.GetListAsync(
                i => i.IsActive && i.CurrentStock <= i.ReorderPoint
            );

            return ingredients;
        }
    }

    /// <summary>
    /// Stok yeterlilik sonucu
    /// </summary>
    public class StockAvailabilityResult
    {
        public bool IsAvailable { get; set; }
        public decimal CurrentStock { get; set; }
        public decimal RequiredStock { get; set; }
        public string? BaseUnitCode { get; set; }
        public string? Reason { get; set; }
    }
}
