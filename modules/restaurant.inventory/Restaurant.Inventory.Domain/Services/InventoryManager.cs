using Microsoft.EntityFrameworkCore;
using Restaurant.Inventory.Entities;
using Restaurant.Inventory.Repositories;
using Restaurant.Inventory.Settings;
using Restaurant.Shared.Data;
using Restaurant.Shared.Organizations;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.Data;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Domain.Services;
using Volo.Abp.Guids;
using Volo.Abp.Settings;

namespace Restaurant.Inventory.Services
{
    /// <summary>
    /// Stok yönetimi domain service
    /// </summary>
    public class InventoryManager : DomainService
    {
        // Çakışma sonrası retry mekanizması, 3 denemeden sonra başarısız olursa AbpDbConcurrencyException fırlatır ve üst katman (AppService) bunu yakalayıp kullanıcıya uygun mesajla döner.
        private const int MaxConcurrencyRetryCount = 3;

        private readonly IIngredientRepository _ingredientRepository;
        private readonly IRepository<IngredientDefinition, Guid> _definitionRepository;
        private readonly IStockTransactionRepository _stockTransactionRepository;
        private readonly IStockBatchRepository _stockBatchRepository;
        private readonly IIngredientCostHistoryRepository _ingredientCostHistoryRepository;
        private readonly ICurrentOrganizationUnit _currentOu;
        private readonly ISettingProvider _settingProvider;
        private readonly BranchOperationStateManager _branchOperationStateManager;
        private readonly IBusinessDayGuard _businessDayGuard;

        public InventoryManager(
            IIngredientRepository ingredientRepository,
            IRepository<IngredientDefinition, Guid> definitionRepository,
            IStockTransactionRepository stockTransactionRepository,
            IStockBatchRepository stockBatchRepository,
            IIngredientCostHistoryRepository ingredientCostHistoryRepository,
            ICurrentOrganizationUnit currentOu,
            ISettingProvider settingProvider,
            BranchOperationStateManager branchOperationStateManager,
            IBusinessDayGuard businessDayGuard)
        {
            _ingredientRepository = ingredientRepository;
            _definitionRepository = definitionRepository;
            _stockTransactionRepository = stockTransactionRepository;
            _stockBatchRepository = stockBatchRepository;
            _ingredientCostHistoryRepository = ingredientCostHistoryRepository;
            _currentOu = currentOu;
            _settingProvider = settingProvider;
            _branchOperationStateManager = branchOperationStateManager;
            _businessDayGuard = businessDayGuard;
        }

        /// <summary>
        /// Stok eksiye düşebilir mi — kararın TEK yeri; ön kontrol yapan servisler de bunu çağırır.
        /// </summary>
        public Task<bool> IsNegativeStockAllowedAsync()
        {
            return _settingProvider.GetAsync<bool>(InventorySettings.AllowNegativeStock);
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

                result[ingredientId] = EvaluateAvailability(
                    ingredient, definitionDict[ingredient.IngredientDefinitionId], quantity, unitCode);
            }

            return result;
        }

        /// <summary>
        /// Tek bir stok kartının istenen miktarı karşılayıp karşılamadığı: miktar tanımın temel
        /// birimine çevrilir ve kartın bakiyesiyle karşılaştırılır. Kart yoksa bakiye 0 sayılır.
        /// Satış yolu ile geçiş hazırlık sayımı aynı kararı buradan alır (<c>SaleStockRule</c>).
        /// </summary>
        public static StockAvailabilityResult EvaluateAvailability(
            Ingredient? card,
            IngredientDefinition definition,
            decimal quantity,
            string unitCode)
        {
            var currentStock = card?.CurrentStock ?? 0m;
            var requiredInBase = definition.ConvertToBaseUnit(quantity, unitCode);
            var isAvailable = currentStock >= requiredInBase;

            return new StockAvailabilityResult
            {
                IsAvailable = isAvailable,
                CurrentStock = currentStock,
                RequiredStock = requiredInBase,
                BaseUnitCode = definition.BaseUnit.Code,
                Reason = isAvailable ? null : "Insufficient stock"
            };
        }

        /// <summary>
        /// Stok düşümü (tüketim, fire, satış, mutfak gönderimi vb.)
        /// </summary>
        /// <param name="quantity">Miktar (pozitif değer - düşüm için)</param>
        /// <param name="referenceNumber">Referans numara (örn: sipariş no)</param>
        /// <param name="orderLineId"> Sipariş satırı ID'si (bkz. StockTransaction.OrderLineId) - sipariş dışı hareketlerde null</param>
        /// <param name="overrideAllowNegative"> Negatif stok izni geçersiz kılınır.</param>
        /// <returns>
        /// Oluşturulan transaction listesi (birden fazla partiye bölünmüşse her parti için ayrı transaction)
        /// </returns>
        public Task<List<StockTransaction>> ConsumeStockAsync(
            Guid ingredientId,
            decimal quantity,
            string unitCode,
            StockTransactionType type,
            string? referenceNumber = null,
            string? notes = null,
            int? orderLineId = null,
            bool? overrideAllowNegative = null,
            bool overrideBranchFreeze = false,
            Guid? orderLineKey = null)
        {
            return ExecuteWithConcurrencyRetryAsync(
                ingredientId,
                () => ConsumeStockOnceAsync(ingredientId, quantity, unitCode, type, referenceNumber, notes, orderLineId, overrideAllowNegative, overrideBranchFreeze, orderLineKey));
        }

        private async Task<List<StockTransaction>> ConsumeStockOnceAsync(
            Guid ingredientId,
            decimal quantity,
            string unitCode,
            StockTransactionType type,
            string? referenceNumber,
            string? notes,
            int? orderLineId = null,
            bool? overrideAllowNegative = null,
            bool overrideBranchFreeze = false,
            Guid? orderLineKey = null)
        {
            var ingredient = await _ingredientRepository.GetAsync(ingredientId);

            // Sayım gibi otoriter çağrılar overrideBranchFreeze=true ile branch freeze guard'ını atlayabilir, aksi halde guard tetiklenir.
            if (!overrideBranchFreeze)
            {
                await _branchOperationStateManager.EnsureStockOperationsAllowedAsync(ingredient.OrganizationUnitId);
                await _businessDayGuard.EnsureDayOpenAsync(ingredient.OrganizationUnitId);
            }
            else
            {
                // Atlanabilen şey YALNIZCA stok dondurmadır. Geçiş kilidi ve şubenin sahipliği
                // atlanamaz: sayım onayı da bir yazmadır ve cutover sırasında paketin kapsamadığı
                // bir stok hareketi üretir, aktif kutulu şubede ise stoğu kutuyla ayrıştırırdı.
                await _branchOperationStateManager.EnsureBranchWritesAllowedAsync(ingredient.OrganizationUnitId);
            }

            var definition = await _definitionRepository.GetAsync(ingredient.IngredientDefinitionId);

            ingredient = await SweepExpiredBatchesAsync(ingredient, definition);

            // Birim dönüşümü
            var quantityInBase = definition.ConvertToBaseUnit(quantity, unitCode);

            var allowNegativeStock = overrideAllowNegative ?? await IsNegativeStockAllowedAsync();

            // Stok yeterli mi diye kontrol edilir.
            if (!allowNegativeStock && ingredient.CurrentStock < quantityInBase)
            {
                throw new BusinessException(InventoryErrorCodes.InsufficientStock)
                    .WithData("IngredientName", definition.Name)
                    .WithData("Required", quantityInBase)
                    .WithData("Available", ingredient.CurrentStock)
                    .WithData("UnitCode", definition.BaseUnit.Code);
            }

            // FEFO: SKT'si en yakın parti ÖNCE, izlenmeyen kova EN SONA çekilir.
            var transactions = new List<StockTransaction>();
            var remaining = quantityInBase;

            var fefoBatches = await _stockBatchRepository.GetFefoOrderedWithStockAsync(ingredientId);

            foreach (var batch in fefoBatches)
            {
                if (remaining <= 0)
                {
                    break;
                }

                var drawn = Math.Min(remaining, batch.Quantity);
                if (drawn <= 0)
                {
                    continue;
                }

                batch.Decrease(drawn);
                await _stockBatchRepository.UpdateAsync(batch, autoSave: true);

                transactions.Add(new StockTransaction(
                    GuidGenerator.Create(), ingredientId, -drawn, type, ingredient.UnitCost,
                    ingredient.OrganizationUnitId, referenceNumber, orderLineId, notes, batch.Id, orderLineKey,
                    batch.BatchNumber, batch.ExpirationDate, ingredient.UnitCost));

                remaining -= drawn;
            }

            // Negatif stoğa izin varsa ve partiler yetmediyse (allowNegativeStock=true iken
            // yukarıdaki yeterlilik kontrolü bilerek atlanmıştı), kalan izlenmeyen kovadan negatife
            // düşürülerek çekilir - StockBatch değişmezi (SUM(batches) == CurrentStock) böylece
            // negatif senaryoda da korunur.
            if (remaining > 0)
            {
                var untrackedBatch = await GetOrCreateBatchAsync(ingredient, batchNumber: null, expirationDate: null);
                untrackedBatch.Decrease(remaining);
                await _stockBatchRepository.UpdateAsync(untrackedBatch, autoSave: true);

                transactions.Add(new StockTransaction(
                    GuidGenerator.Create(), ingredientId, -remaining, type, ingredient.UnitCost,
                    ingredient.OrganizationUnitId, referenceNumber, orderLineId, notes, untrackedBatch.Id, orderLineKey,
                    untrackedBatch.BatchNumber, untrackedBatch.ExpirationDate, ingredient.UnitCost));
            }

            // Stok düşür (entity metodu kullan) - toplam üzerinden TEK seferde (partiler zaten
            // kendi payını yukarıda ayrı ayrı düşürdü).
            ingredient.AdjustStock(-quantityInBase, notes ?? $"Consumed via {type}", allowNegativeStock);

            await _ingredientRepository.UpdateAsync(ingredient, autoSave: true);

            foreach (var transaction in transactions)
            {
                await _stockTransactionRepository.InsertAsync(transaction, autoSave: true);
            }

            return transactions;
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
            // Önce tüm stokları kontrol et (tenant negatif stoğa izin vermiyorsa)
            if (!await IsNegativeStockAllowedAsync())
            {
                var availability = await CheckStockAvailabilityAsync(requirements);

                var insufficientItems = availability
                    .Where(x => !x.Value.IsAvailable)
                    .Select(x => x.Key)
                    .ToList();

                if (insufficientItems.Any())
                {
                    var ingredientNames = await _ingredientRepository.GetDefinitionNamesAsync(insufficientItems);

                    throw new BusinessException(InventoryErrorCodes.BulkInsufficientStock)
                        .WithData("Ingredients", string.Join(", ", ingredientNames));
                }
            }

            // Hepsi yeterliyse düşüm yap
            var transactions = new List<StockTransaction>();

            foreach (var (ingredientId, (quantity, unitCode)) in requirements)
            {
                var lineTransactions = await ConsumeStockAsync(
                    ingredientId,
                    quantity,
                    unitCode,
                    type,
                    referenceNumber,
                    $"Bulk consumption - {referenceNumber}"
                );

                transactions.AddRange(lineTransactions);
            }

            return transactions;
        }

        /// <summary>
        /// Stok ekle (alış, iade, düzeltme için)
        /// </summary>
        public Task<StockTransaction> AddStockAsync(
            Guid ingredientId,
            decimal quantity,
            string unitCode,
            StockTransactionType type,
            decimal? unitCost = null,
            string? referenceNumber = null,
            string? notes = null,
            int? orderLineId = null,
            bool? overrideAllowNegative = null,
            string? batchNumber = null,
            DateTime? expirationDate = null,
            bool overrideBranchFreeze = false,
            Guid? orderLineKey = null)
        {
            if (expirationDate.HasValue && string.IsNullOrWhiteSpace(batchNumber))
            {
                throw new BusinessException(InventoryErrorCodes.BatchNumberRequiredWhenExpirationDateSet);
            }

            return ExecuteWithConcurrencyRetryAsync(
                ingredientId,
                () => AddStockOnceAsync(ingredientId, quantity, unitCode, type, unitCost, referenceNumber, notes, orderLineId, overrideAllowNegative, batchNumber, expirationDate, overrideBranchFreeze, orderLineKey));
        }

        private async Task<StockTransaction> AddStockOnceAsync(
            Guid ingredientId,
            decimal quantity,
            string unitCode,
            StockTransactionType type,
            decimal? unitCost,
            string? referenceNumber,
            string? notes,
            int? orderLineId = null,
            bool? overrideAllowNegative = null,
            string? batchNumber = null,
            DateTime? expirationDate = null,
            bool overrideBranchFreeze = false,
            Guid? orderLineKey = null)
        {
            var ingredient = await _ingredientRepository.GetAsync(ingredientId);

            // ConsumeStockOnceAsync'teki aynı merkezi guard, aynı gerekçeyle.
            if (!overrideBranchFreeze)
            {
                await _branchOperationStateManager.EnsureStockOperationsAllowedAsync(ingredient.OrganizationUnitId);
                await _businessDayGuard.EnsureDayOpenAsync(ingredient.OrganizationUnitId);
            }
            else
            {
                // Bayrak yalnız stok dondurmayı atlar; geçiş kilidi ve şubenin
                // sahipliği her hâlükârda sorulur (ConsumeStockOnceAsync ile aynı gerekçe).
                await _branchOperationStateManager.EnsureBranchWritesAllowedAsync(ingredient.OrganizationUnitId);
            }

            var definition = await _definitionRepository.GetAsync(ingredient.IngredientDefinitionId);

            // Birim dönüşümü
            var quantityInBase = definition.ConvertToBaseUnit(quantity, unitCode);

            // UnitCost null ise maliyet güncellemesi yapılmaz, aksi halde base-unit başına çevrilir.
            var unitCostInBase = unitCost.HasValue
                ? definition.ConvertUnitCostToBaseUnit(unitCost.Value, unitCode)
                : (decimal?)null;

            // Ağırlıklı ortalama maliyet, stok artırılmadan ÖNCEKİ miktar üzerinden hesaplanmalı;
            // aksi halde quantityInBase hem eski (güncellenmiş) stokta hem de ayrıca eklenen
            // kısımda olmak üzere iki kez sayılır ve yeni birim maliyet olması gerekenden yüksek çıkar.
            // Her retry denemesi bu değeri TAZE ingredient'ten yeniden okuduğundan (bkz. AddStockAsync),
            // çakışma sonrası da hesap tutarlı kalır.
            var stockBeforeAdd = ingredient.CurrentStock;

            var allowNegativeStock = overrideAllowNegative ?? await IsNegativeStockAllowedAsync();

            // Stok artır
            ingredient.AdjustStock(quantityInBase, notes ?? $"Added via {type}", allowNegativeStock);

            decimal? costHistoryOldUnitCost = null;
            decimal? costHistoryNewUnitCost = null;

            if (unitCostInBase.HasValue && (type == StockTransactionType.Purchase || type == StockTransactionType.Transfer || type == StockTransactionType.Production))
            {
                decimal newUnitCost;

                if (stockBeforeAdd < 0)
                {
                    newUnitCost = unitCostInBase.Value;
                }
                else
                {
                    // Basit ortalama maliyet hesabı (ileride FIFO/LIFO eklenebilir)
                    var totalValue = (stockBeforeAdd * ingredient.UnitCost) +
                                     (quantityInBase * unitCostInBase.Value);
                    newUnitCost = totalValue / ingredient.CurrentStock;
                }

                var oldUnitCost = ingredient.UnitCost;
                ingredient.SetUnitCost(newUnitCost, ingredient.Currency);

                if (oldUnitCost != newUnitCost)
                {
                    costHistoryOldUnitCost = oldUnitCost;
                    costHistoryNewUnitCost = newUnitCost;
                }
            }

            await _ingredientRepository.UpdateAsync(ingredient, autoSave: true);

            if (costHistoryOldUnitCost.HasValue)
            {
                await _ingredientCostHistoryRepository.InsertAsync(
                    new IngredientCostHistory(
                        GuidGenerator.Create(),
                        ingredient.Id,
                        ingredient.IngredientDefinitionId,
                        costHistoryOldUnitCost.Value,
                        costHistoryNewUnitCost!.Value,
                        ingredient.Currency,
                        ingredient.OrganizationUnitId,
                        referenceNumber: referenceNumber,
                        transactionType: type),
                    autoSave: true);
            }

            var batch = await GetOrCreateBatchAsync(ingredient, batchNumber, expirationDate);
            batch.Increase(quantityInBase);
            await _stockBatchRepository.UpdateAsync(batch, autoSave: true);

            var transaction = new StockTransaction(
                GuidGenerator.Create(),
                ingredientId,
                quantityInBase, // Pozitif (giriş)
                type,
                unitCostInBase ?? ingredient.UnitCost,
                ingredient.OrganizationUnitId,
                referenceNumber,
                orderLineId,
                notes,
                batch.Id,
                orderLineKey,
                batch.BatchNumber,
                batch.ExpirationDate,
                ingredient.UnitCost
            );

            await _stockTransactionRepository.InsertAsync(transaction, autoSave: true);

            return transaction;
        }

        /// <summary>
        /// Stok iadesi (satıcıya geri gönderim). İade FEFO ile birden fazla partiden düşülebilir; her parti için
        /// ayrı hareket yazılır, hareketi yansıtan veritabanı partileri aynı miktarlarla düşebilsin diye.
        /// </summary>
        public Task<List<StockTransaction>> ReturnStockToSupplierAsync(
            Guid ingredientId,
            decimal quantity,
            string unitCode,
            decimal unitCostAtReceipt,
            string? referenceNumber = null,
            string? notes = null,
            bool overrideBranchFreeze = false)
        {
            return ExecuteWithConcurrencyRetryAsync(
                ingredientId,
                () => ReturnStockToSupplierOnceAsync(ingredientId, quantity, unitCode, unitCostAtReceipt, referenceNumber, notes, overrideBranchFreeze));
        }

        private async Task<List<StockTransaction>> ReturnStockToSupplierOnceAsync(
            Guid ingredientId,
            decimal quantity,
            string unitCode,
            decimal unitCostAtReceipt,
            string? referenceNumber,
            string? notes,
            bool overrideBranchFreeze)
        {
            var ingredient = await _ingredientRepository.GetAsync(ingredientId);

            if (!overrideBranchFreeze)
            {
                await _branchOperationStateManager.EnsureStockOperationsAllowedAsync(ingredient.OrganizationUnitId);
                await _businessDayGuard.EnsureDayOpenAsync(ingredient.OrganizationUnitId);
            }
            else
            {
                // Bayrak yalnız stok dondurmayı atlar (aynı gerekçe).
                await _branchOperationStateManager.EnsureBranchWritesAllowedAsync(ingredient.OrganizationUnitId);
            }

            var definition = await _definitionRepository.GetAsync(ingredient.IngredientDefinitionId);

            ingredient = await SweepExpiredBatchesAsync(ingredient, definition);

            var quantityInBase = definition.ConvertToBaseUnit(quantity, unitCode);
            var unitCostAtReceiptInBase = definition.ConvertUnitCostToBaseUnit(unitCostAtReceipt, unitCode);

            var allowNegativeStock = await IsNegativeStockAllowedAsync();

            if (!allowNegativeStock && ingredient.CurrentStock < quantityInBase)
            {
                throw new BusinessException(InventoryErrorCodes.InsufficientStock)
                    .WithData("IngredientName", definition.Name)
                    .WithData("Required", quantityInBase)
                    .WithData("Available", ingredient.CurrentStock)
                    .WithData("UnitCode", definition.BaseUnit.Code);
            }

            // Stok düşülmeden önceki miktar ve maliyet bilgisi, yeni birim maliyet hesaplaması için saklanır.
            var stockBeforeReturn = ingredient.CurrentStock;
            var remainingStock = stockBeforeReturn - quantityInBase;
            var oldUnitCost = ingredient.UnitCost;
            decimal newUnitCost;

            if (remainingStock <= 0)
            {
                newUnitCost = oldUnitCost;
            }
            else
            {
                var totalValueBefore = stockBeforeReturn * oldUnitCost;
                var totalValueAfter = totalValueBefore - (quantityInBase * unitCostAtReceiptInBase);
                newUnitCost = Math.Max(totalValueAfter, 0) / remainingStock;
            }

            ingredient.SetUnitCost(newUnitCost, ingredient.Currency);

            var remaining = quantityInBase;
            var draws = new List<(StockBatch Batch, decimal Quantity)>();

            var fefoBatches = await _stockBatchRepository.GetFefoOrderedWithStockAsync(ingredientId);
            foreach (var batch in fefoBatches)
            {
                if (remaining <= 0)
                {
                    break;
                }

                var drawn = Math.Min(remaining, batch.Quantity);
                if (drawn <= 0)
                {
                    continue;
                }

                batch.Decrease(drawn);
                await _stockBatchRepository.UpdateAsync(batch, autoSave: true);
                draws.Add((batch, drawn));
                remaining -= drawn;
            }

            if (remaining > 0)
            {
                var untrackedBatch = await GetOrCreateBatchAsync(ingredient, batchNumber: null, expirationDate: null);
                untrackedBatch.Decrease(remaining);
                await _stockBatchRepository.UpdateAsync(untrackedBatch, autoSave: true);
                draws.Add((untrackedBatch, remaining));
            }

            ingredient.AdjustStock(-quantityInBase, notes ?? "Supplier return", allowNegativeStock);

            await _ingredientRepository.UpdateAsync(ingredient, autoSave: true);

            if (oldUnitCost != newUnitCost)
            {
                await _ingredientCostHistoryRepository.InsertAsync(
                    new IngredientCostHistory(
                        GuidGenerator.Create(),
                        ingredient.Id,
                        ingredient.IngredientDefinitionId,
                        oldUnitCost,
                        newUnitCost,
                        ingredient.Currency,
                        ingredient.OrganizationUnitId,
                        referenceNumber: referenceNumber,
                        transactionType: StockTransactionType.SupplierReturn),
                    autoSave: true);
            }

            var transactions = new List<StockTransaction>();
            foreach (var (batch, drawn) in draws)
            {
                var transaction = new StockTransaction(
                    GuidGenerator.Create(),
                    ingredientId,
                    -drawn,
                    StockTransactionType.SupplierReturn,
                    unitCostAtReceiptInBase,
                    ingredient.OrganizationUnitId,
                    referenceNumber,
                    orderLineId: null,
                    notes,
                    batch.Id,
                    batchNumber: batch.BatchNumber,
                    expirationDate: batch.ExpirationDate,
                    ingredientUnitCostAfter: ingredient.UnitCost);

                await _stockTransactionRepository.InsertAsync(transaction, autoSave: true);
                transactions.Add(transaction);
            }

            return transactions;
        }

        /// <summary>
        /// Kutunun yazdığı stok hareketinin miktarını şubenin stok kartına ve hareketin partisine uygular.
        /// Kutunun kararı yeniden hesaplanmaz: parti seçimi ve miktar kutudandır, bakiye eksiye düşse de
        /// hareket uygulanır, stok dondurma ve iş günü kontrolü yapılmaz. Kartın birim maliyeti hareketin
        /// taşıdığı, kutudaki hareket sonrası maliyettir (<see cref="ApplyBranchUnitCostAsync"/>).
        /// <para>
        /// Kart ya da parti başka bir şubenin ya da başka bir malzemenin kaydıysa hareket reddedilir.
        /// Stok kartı ya da parti bulutta yoksa oluşturulur. Kartın kimliği tanımdan türetildiği için
        /// tanım, kart kimliğini veren tanım aranarak bulunur. Çağıran hareketi aynı iş birimine eklemiş
        /// olmalıdır; kayıt çağıranın kaydıyla birlikte yapılır.
        /// </para>
        /// </summary>
        /// <returns>Birim maliyeti değişen malzemenin tanım kimliği; maliyet değişmediyse <c>null</c>.</returns>
        public async Task<Guid?> ApplyBranchStockTransactionAsync(StockTransaction transaction)
        {
            // Parti karttan önce bağlama eklenir: kartın açılışı kaydı tetikler ve hareket, partisi
            // bağlamda yoksa yabancı anahtarla reddedilir.
            if (transaction.BatchId.HasValue)
            {
                StockBatch? batch;
                var dataFilter = LazyServiceProvider.LazyGetRequiredService<IDataFilter>();
                using (dataFilter.Disable<ISoftDelete>())
                using (dataFilter.Disable<IMultiOrganizationUnit>())
                {
                    batch = await _stockBatchRepository.FindAsync(transaction.BatchId.Value, includeDetails: false);
                }

                if (batch == null)
                {
                    // Parti kimliği numara ve tarihten türetildiği için geri çözülemez; değerler hareketten
                    // gelir. Partisiz tüketimin partisinde ikisi de boştur.
                    batch = new StockBatch(
                        transaction.BatchId.Value, transaction.IngredientId, transaction.OrganizationUnitId,
                        transaction.BatchNumber, transaction.ExpirationDate, transaction.CreationTime);
                    await _stockBatchRepository.InsertAsync(batch);
                }
                else if (batch.OrganizationUnitId != transaction.OrganizationUnitId || batch.IngredientId != transaction.IngredientId)
                {
                    throw ScopeMismatch(transaction);
                }

                // Hareket miktarı işaretlidir: çıkış partiyi azaltır, giriş artırır.
                batch.Increase(transaction.Quantity);
            }

            var ingredient = await FindOrCreateCardOfBranchTransactionAsync(transaction);
            ingredient.AdjustStock(transaction.Quantity, $"Branch {transaction.Type}", allowNegative: true);
            var costChanged = await ApplyBranchUnitCostAsync(ingredient, transaction);
            await _ingredientRepository.UpdateAsync(ingredient);

            return costChanged ? ingredient.IngredientDefinitionId : null;
        }

        /// <summary>
        /// Kartın birim maliyetini hareketin taşıdığı hareket sonrası maliyete çeker ve değişimi maliyet
        /// geçmişine yazar. Aynı kartta daha sonra yapılmış ve maliyet taşıyan bir hareket bulutta zaten
        /// uygulanmışsa maliyete dokunmaz: hareketler bulutta kutudaki sırayla gelmeyebilir ve geç gelen
        /// eski bir hareket kartı geçmişteki maliyete geri götürürdü.
        /// </summary>
        private async Task<bool> ApplyBranchUnitCostAsync(Ingredient ingredient, StockTransaction transaction)
        {
            if (!transaction.IngredientUnitCostAfter.HasValue)
            {
                return false;
            }

            var dataFilter = LazyServiceProvider.LazyGetRequiredService<IDataFilter>();
            using (dataFilter.Disable<IMultiOrganizationUnit>())
            {
                var query = await _stockTransactionRepository.GetQueryableAsync();
                var hasLaterCost = await query.AnyAsync(x =>
                    x.IngredientId == transaction.IngredientId &&
                    x.Id != transaction.Id &&
                    x.IngredientUnitCostAfter != null &&
                    x.CreationTime > transaction.CreationTime);

                if (hasLaterCost)
                {
                    return false;
                }
            }

            var oldUnitCost = ingredient.UnitCost;
            var newUnitCost = transaction.IngredientUnitCostAfter.Value;
            if (oldUnitCost == newUnitCost)
            {
                return false;
            }

            ingredient.SetUnitCost(newUnitCost, ingredient.Currency);
            await _ingredientCostHistoryRepository.InsertAsync(
                new IngredientCostHistory(
                    GuidGenerator.Create(),
                    ingredient.Id,
                    ingredient.IngredientDefinitionId,
                    oldUnitCost,
                    newUnitCost,
                    ingredient.Currency,
                    ingredient.OrganizationUnitId,
                    referenceNumber: transaction.ReferenceNumber,
                    transactionType: transaction.Type));

            return true;
        }

        private async Task<Ingredient> FindOrCreateCardOfBranchTransactionAsync(StockTransaction transaction)
        {
            var dataFilter = LazyServiceProvider.LazyGetRequiredService<IDataFilter>();
            using (dataFilter.Disable<ISoftDelete>())
            using (dataFilter.Disable<IMultiOrganizationUnit>())
            {
                var known = await _ingredientRepository.FindAsync(transaction.IngredientId);
                if (known != null && known.OrganizationUnitId != transaction.OrganizationUnitId)
                {
                    throw ScopeMismatch(transaction);
                }

                if (known != null && !known.IsDeleted)
                {
                    return known;
                }
            }

            var definitionIds = await (await _definitionRepository.GetQueryableAsync()).Select(x => x.Id).ToListAsync();
            var definitionId = definitionIds.FirstOrDefault(id =>
                IngredientStockCardId.Create(CurrentTenant.Id, id, transaction.OrganizationUnitId) == transaction.IngredientId);
            if (definitionId == Guid.Empty)
            {
                throw new BusinessException(InventoryErrorCodes.IngredientDefinitionNotFound)
                    .WithData("IngredientId", transaction.IngredientId);
            }

            return await CreateOrRestoreIngredientAsync(definitionId, transaction.OrganizationUnitId);
        }

        private static BusinessException ScopeMismatch(StockTransaction transaction) =>
            new BusinessException(InventoryErrorCodes.BranchStockTransactionScopeMismatch)
                .WithData("IngredientId", transaction.IngredientId)
                .WithData("BatchId", transaction.BatchId?.ToString() ?? string.Empty);

        /// <summary>
        /// Verilen ingredient ve batch bilgisiyle eşleşen parti varsa onu döner, yoksa yeni bir StockBatch yaratır ve döner.
        /// Kimlik <see cref="StockBatchId"/> kuralıyla üretilir; son kullanma saati farklı ama günü aynı parti
        /// aynı kimliği alır ve kimlikle bulunur. Kimlikle arama değişiklik izleyicisine de bakar: eşzamanlılık
        /// yeniden denemesinde önceki denemenin kaydedilmemiş partisi bağlamda durur.
        /// </summary>
        private async Task<StockBatch> GetOrCreateBatchAsync(Ingredient ingredient, string? batchNumber, DateTime? expirationDate)
        {
            var batchId = StockBatchId.Create(ingredient.Id, batchNumber, expirationDate);
            var existing = await _stockBatchRepository.FindAsync(ingredient.Id, batchNumber, expirationDate)
                           ?? await _stockBatchRepository.FindAsync(batchId, includeDetails: false);
            if (existing != null)
            {
                return existing;
            }

            var batch = new StockBatch(
                batchId, ingredient.Id, ingredient.OrganizationUnitId, batchNumber, expirationDate, Clock.Now);

            await _stockBatchRepository.InsertAsync(batch, autoSave: true);

            return batch;
        }

        /// <summary>
        /// SKT'si geçmiş partileri bulur ve her biri için: <br></br>
        /// <c>(1) parti miktarını sıfırlar,</c><br></br>
        /// <c>(2) ingredient.CurrentStock'tan düşer,</c><br></br>
        /// <c>(3) StockTransactionType.Waste tipi transaction yazar. Bu sayede SKT'si geçmiş partiler.</c><br></br>
        /// <c>(4) ingredient güncellenir. Bu işlem, her stok düşümü öncesinde çağrılır.</c>
        /// </summary>
        private async Task<Ingredient> SweepExpiredBatchesAsync(Ingredient ingredient, IngredientDefinition definition)
        {
            var expiredBatches = await _stockBatchRepository.GetExpiredWithStockAsync(ingredient.Id, Clock.Now);

            if (expiredBatches.Count == 0)
            {
                return ingredient;
            }

            foreach (var batch in expiredBatches)
            {
                var wastedQuantity = batch.Quantity;

                batch.Decrease(wastedQuantity);
                await _stockBatchRepository.UpdateAsync(batch, autoSave: true);

                ingredient.AdjustStock(-wastedQuantity, "Auto-waste: batch expired", allowNegative: true);

                var transaction = new StockTransaction(
                    GuidGenerator.Create(),
                    ingredient.Id,
                    -wastedQuantity,
                    StockTransactionType.Waste,
                    ingredient.UnitCost,
                    ingredient.OrganizationUnitId,
                    referenceNumber: batch.BatchNumber,
                    orderLineId: null,
                    notes: $"Auto-waste: batch expired (SKT: {batch.ExpirationDate:yyyy-MM-dd})",
                    batchId: batch.Id,
                    batchNumber: batch.BatchNumber,
                    expirationDate: batch.ExpirationDate,
                    ingredientUnitCostAfter: ingredient.UnitCost);

                await _stockTransactionRepository.InsertAsync(transaction, autoSave: true);
            }

            await _ingredientRepository.UpdateAsync(ingredient, autoSave: true);

            return ingredient;
        }

        /// <summary>
        /// Verilen şubede, SKT'si yaklaşan ve hâlâ kalan miktarı olan partileri döner. withinDays parametresi, kaç gün içinde SKT'si dolacak partilerin listeleneceğini belirler.
        /// </summary>
        public Task<List<StockBatch>> GetExpiringBatchesAsync(Guid organizationUnitId, int withinDays)
        {
            var threshold = Clock.Now.Date.AddDays(withinDays);
            return _stockBatchRepository.GetExpiringAsync(organizationUnitId, threshold);
        }

        /// <summary>
        /// Verilen ingredientId için, çakışma (concurrency) hatası alındığında belirli sayıda retry yapar. Eğer retry sayısı aşılırsa BusinessException fırlatır. Bu mekanizma, stok düşümü veya ekleme işlemlerinde çakışma durumlarını yönetmek için kullanılır.
        /// </summary>
        private async Task<T> ExecuteWithConcurrencyRetryAsync<T>(Guid ingredientId, Func<Task<T>> action)
        {
            for (var attempt = 1; ; attempt++)
            {
                try
                {
                    return await action();
                }
                catch (AbpDbConcurrencyException ex)
                {
                    if (attempt >= MaxConcurrencyRetryCount)
                    {
                        throw new BusinessException(InventoryErrorCodes.StockConcurrencyConflict)
                            .WithData("IngredientId", ingredientId);
                    }

                    await ReloadConflictingEntriesAsync(ex);
                }
            }
        }

        /// <summary>
        /// AbpDbConcurrencyException içindeki çakışan entity'leri yeniden yükler. Bu sayede bir sonraki retry denemesinde güncel verilerle işlem yapılabilir.
        /// </summary>
        private static async Task ReloadConflictingEntriesAsync(AbpDbConcurrencyException exception)
        {
            if (exception.InnerException is not DbUpdateConcurrencyException concurrencyException)
            {
                return;
            }

            foreach (var entry in concurrencyException.Entries)
            {
                await entry.ReloadAsync();
            }
        }

        /// <summary>
        /// İptal edilen transferin teslim alınmamış satırlarını kaynak şubenin stok kartına gönderim birim
        /// maliyetiyle geri yazar ve stoğu değişen malzeme tanımlarını döner. Kaynak şubenin yazarı çağırır:
        /// kutulu şubede kutu, diğer şubede bulut.
        /// </summary>
        public async Task<List<Guid>> RestoreCancelledTransferToSourceAsync(
            StockTransfer transfer, string notes, bool overrideBranchFreeze)
        {
            var restoredDefinitionIds = new List<Guid>();

            // Kaynak şube ambient şubeden farklı olabilir.
            using (LazyServiceProvider.LazyGetRequiredService<IDataFilter>().Disable<IMultiOrganizationUnit>())
            {
                foreach (var line in transfer.Lines.Where(x => x.ReceivedQuantity is null))
                {
                    var sourceCard = await GetOrCreateIngredientAsync(line.IngredientDefinitionId, transfer.SourceOrganizationUnitId);

                    await AddStockAsync(
                        sourceCard.Id,
                        line.SentQuantity,
                        line.UnitCode,
                        StockTransactionType.Transfer,
                        unitCost: line.UnitCostAtSend,
                        referenceNumber: transfer.TransferNumber,
                        notes: notes,
                        overrideBranchFreeze: overrideBranchFreeze);

                    restoredDefinitionIds.Add(line.IngredientDefinitionId);
                }
            }

            return restoredDefinitionIds.Distinct().ToList();
        }

        /// <summary>
        /// Ambient (o anki HTTP isteğinin) şubesi için stok kaydını getirir/oluşturur. Eğer ingredientDefinitionId ile eşleşen bir Ingredient yoksa, yeni bir Ingredient yaratır ve döner.
        /// </summary>
        public Task<Ingredient> GetOrCreateIngredientAsync(Guid ingredientDefinitionId)
        {
            var organizationUnitId = OrganizationUnitContextGuard.GetRequiredCurrentOrganizationUnitId(_currentOu);
            return GetOrCreateIngredientAsync(ingredientDefinitionId, organizationUnitId);
        }

        /// <summary>
        /// Verilen şube ve ingredientDefinitionId için stok kaydını getirir/oluşturur. Eğer eşleşen bir Ingredient yoksa, yeni bir Ingredient yaratır ve döner.
        /// </summary>
        public async Task<Ingredient> GetOrCreateIngredientAsync(Guid ingredientDefinitionId, Guid organizationUnitId)
        {
            var existing = await _ingredientRepository.FirstOrDefaultAsync(
                i => i.IngredientDefinitionId == ingredientDefinitionId && i.OrganizationUnitId == organizationUnitId);

            if (existing != null)
            {
                return existing;
            }

            var definitionExists = await _definitionRepository.AnyAsync(d => d.Id == ingredientDefinitionId);
            if (!definitionExists)
            {
                throw new BusinessException(InventoryErrorCodes.IngredientDefinitionNotFound)
                    .WithData("IngredientDefinitionId", ingredientDefinitionId);
            }

            return await CreateOrRestoreIngredientAsync(ingredientDefinitionId, organizationUnitId);
        }

        /// <summary>
        /// Şubenin stok kartını türetilmiş kimlikle (<see cref="IngredientStockCardId"/>) açar. Aynı
        /// kimlikte silinmiş bir kart varsa yenisi eklenmez, o kart canlandırılır; yoksa birincil
        /// anahtar çakışırdı. Tanımın varlığını çağıran doğrular.
        ///
        /// <para>
        /// Canlanan kartın bakiyesi, partileri, geçmişi ve ayarları korunur: hepsi bu karta bağlıdır,
        /// sıfırlamak kalan stoğu sahipsiz bırakırdı. Kart ise her zaman aktif döner; üzerinde
        /// hareket olan hammadde kullanımdadır ve pasif kalırsa düşük stok listesinden düşerdi.
        /// </para>
        /// </summary>
        public async Task<Ingredient> CreateOrRestoreIngredientAsync(Guid ingredientDefinitionId, Guid organizationUnitId)
        {
            var id = IngredientStockCardId.Create(CurrentTenant.Id, ingredientDefinitionId, organizationUnitId);

            Ingredient? known;
            var dataFilter = LazyServiceProvider.LazyGetRequiredService<IDataFilter>();
            using (dataFilter.Disable<ISoftDelete>())
            using (dataFilter.Disable<IMultiOrganizationUnit>())
            {
                known = await _ingredientRepository.FindAsync(id);
            }

            if (known != null)
            {
                if (known.IsDeleted)
                {
                    known.IsDeleted = false;
                    known.DeletionTime = null;
                    known.DeleterId = null;
                    known.Activate();
                    await _ingredientRepository.UpdateAsync(known, autoSave: true);
                }

                return known;
            }

            var ingredient = new Ingredient(id, ingredientDefinitionId, unitCost: 0)
            {
                OrganizationUnitId = organizationUnitId
            };

            await _ingredientRepository.InsertAsync(ingredient, autoSave: true);

            return ingredient;
        }

        /// <summary>
        /// Tüketim (consumption) olarak sayılacak transaction tipleri. Sale ve Waste hareketleri, günlük tüketim hızının hesaplanmasında dikkate alınır.
        /// </summary>
        private static readonly StockTransactionType[] ConsumptionTransactionTypes =
        {
            StockTransactionType.Sale, StockTransactionType.Waste
        };

        /// <summary>
        /// Verilen ingredientId'ler için, son lookbackDays gününde gerçekleşen tüketim miktarlarını günlük ortalama olarak döner. Tüketim, Sale ve Waste transaction tipleri ile sayılır. Eğer lookbackDays <= 0 ise boş bir sözlük döner.
        /// </summary>
        public async Task<Dictionary<Guid, decimal>> GetDailyConsumptionRatesAsync(
            IEnumerable<Guid> ingredientIds,
            int lookbackDays)
        {
            var ids = ingredientIds.ToList();
            var result = new Dictionary<Guid, decimal>();

            if (ids.Count == 0 || lookbackDays <= 0)
            {
                return result;
            }

            var endDateExclusive = Clock.Now.Date.AddDays(1);
            var startDate = endDateExclusive.AddDays(-lookbackDays);

            var signedSums = await _stockTransactionRepository.GetSignedQuantitySumByIngredientAsync(
                ids, ConsumptionTransactionTypes, startDate, endDateExclusive);

            foreach (var id in ids)
            {
                signedSums.TryGetValue(id, out var signedSum);
                var consumed = -signedSum;
                result[id] = Math.Max(consumed, 0) / lookbackDays;
            }

            return result;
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
