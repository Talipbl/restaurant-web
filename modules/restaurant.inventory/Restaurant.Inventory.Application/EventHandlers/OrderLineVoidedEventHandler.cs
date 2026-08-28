using Microsoft.Extensions.Localization;
using Restaurant.Inventory.Entities;
using Restaurant.Inventory.Features;
using Restaurant.Inventory.Localization;
using Restaurant.Inventory.Services;
using Restaurant.Order;
using Restaurant.Order.Etos;
using System;
using System.Threading.Tasks;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.EventBus;
using Volo.Abp.Features;

namespace Restaurant.Inventory.EventHandlers
{
    /// <summary>
    /// Bir sipariş satırı İkram veya Zayi olarak işaretlendiğinde (OrderLineVoidedEto) tetiklenir.
    /// Type=Comp iken stok hareketi YOKTUR (ikram edilen ürün fiilen üretilip tüketilmiştir). 
    /// Type=Waste iken, bu satır için daha önce düşülmüş Sale hareketleri StockTransaction.OrderLineId üzerinden
    /// bulunur ve TERS KAYIT ÇİFTİ ile telafi edilir: pozitif bir "+Sale" kaydı orijinal düşümü
    /// nötrler, ardından aynı miktar "Waste" tipinde tekrar düşülür. Böylece: (a) orijinal Sale
    /// hareketi hiç DEĞİŞTİRİLMEZ (StockTransaction mutasyonsuz bir defter - bkz. REST-137), (b)
    /// net stok değişimi sıfırdır, (c) raporlarda tüketim artık doğru şekilde Waste altında görünür.
    /// Senkron/aynı-UOW çağrı deseni (onUnitOfWorkComplete:false) nedeniyle ayrı bir idempotency
    /// tablosuna gerek yoktur - Order tarafındaki satır geçiş kontrolü (Comp/Waste terminal durum)
    /// aynı satırın iki kez telafi edilmesini zaten engeller.
    /// </summary>
    public class OrderLineVoidedEventHandler : ILocalEventHandler<OrderLineVoidedEto>, ITransientDependency
    {
        private readonly IRepository<StockTransaction, Guid> _stockTransactionRepository;
        private readonly IRepository<Ingredient, Guid> _ingredientRepository;
        private readonly IRepository<IngredientDefinition, Guid> _ingredientDefinitionRepository;
        private readonly InventoryManager _inventoryManager;
        private readonly IStringLocalizer<InventoryResource> _localizer;
        private readonly IFeatureChecker _featureChecker;

        public OrderLineVoidedEventHandler(
            IRepository<StockTransaction, Guid> stockTransactionRepository,
            IRepository<Ingredient, Guid> ingredientRepository,
            IRepository<IngredientDefinition, Guid> ingredientDefinitionRepository,
            InventoryManager inventoryManager,
            IStringLocalizer<InventoryResource> localizer,
            IFeatureChecker featureChecker)
        {
            _stockTransactionRepository = stockTransactionRepository;
            _ingredientRepository = ingredientRepository;
            _ingredientDefinitionRepository = ingredientDefinitionRepository;
            _inventoryManager = inventoryManager;
            _localizer = localizer;
            _featureChecker = featureChecker;
        }

        /// <summary>bkz. REST-259/REST-260/262 - OrderLineStockConsumptionService.ConsumeAsync İLE
        /// AYNI guard ve AYNI KARAR (sessizce atla, hata fırlatma): Inventory kapalıyken zaten
        /// hiçbir Sale hareketi oluşmadığından telafi edilecek bir şey yok; hata fırlatmak Order'ın
        /// zayi/ikram akışını (Inventory'nin durumundan bağımsız olması gereken bir işlemi) bloke ederdi.</summary>
        public async Task HandleEventAsync(OrderLineVoidedEto eventData)
        {
            if (eventData.Type != OrderLineStatus.Waste)
            {
                return;
            }

            if (!await _featureChecker.IsEnabledAsync(InventoryFeatures.GroupName))
            {
                return;
            }

            var consumedTransactions = await _stockTransactionRepository.GetListAsync(x =>
                x.OrderLineId == eventData.OrderLineId && x.Type == StockTransactionType.Sale);

            foreach (var transaction in consumedTransactions)
            {
                // Sale hareketleri negatif (çıkış) kaydedilir; geri eklenecek pozitif miktarı
                // elde etmek için toplamı negatife çeviriyoruz.
                var reversalQuantity = -transaction.Quantity;

                if (reversalQuantity <= 0)
                {
                    continue;
                }

                var ingredient = await _ingredientRepository.GetAsync(transaction.IngredientId);
                var definition = await _ingredientDefinitionRepository.GetAsync(ingredient.IngredientDefinitionId);
                var baseUnitCode = definition.BaseUnit.Code;

                await _inventoryManager.AddStockAsync(
                    transaction.IngredientId,
                    reversalQuantity,
                    baseUnitCode,
                    StockTransactionType.Sale,
                    unitCost: transaction.UnitCost,
                    referenceNumber: eventData.OrderNumber,
                    orderLineId: eventData.OrderLineId);

                await _inventoryManager.ConsumeStockAsync(
                    transaction.IngredientId,
                    reversalQuantity,
                    baseUnitCode,
                    StockTransactionType.Waste,
                    referenceNumber: eventData.OrderNumber,
                    notes: BuildWasteNote(eventData.WasteReason),
                    orderLineId: eventData.OrderLineId);
            }
        }

        private string? BuildWasteNote(WasteReason? wasteReason)
        {
            if (!wasteReason.HasValue)
            {
                return null;
            }

            var reasonText = _localizer[$"WasteReason:{(int)wasteReason.Value}"];
            return _localizer["Note:WasteReason", reasonText].Value;
        }
    }
}
