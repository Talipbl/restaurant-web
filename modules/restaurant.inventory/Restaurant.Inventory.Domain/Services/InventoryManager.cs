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
        /// <summary>
        /// REST-76: Ingredient.ConcurrencyStamp (her ABP AggregateRoot'ta otomatik gelir) üzerinden
        /// eşzamanlı stok düşümü/eklemesi çakışmalarında yapılacak azami yeniden deneme sayısı.
        /// </summary>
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

        private Task<bool> IsNegativeStockAllowedAsync()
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
        /// <param name="orderLineId">Sipariş satırı ID'si (bkz. StockTransaction.OrderLineId) - sipariş dışı hareketlerde null</param>
        /// <param name="overrideAllowNegative">
        /// null (varsayılan) iken davranış InventorySettings.AllowNegativeStock ayarından okunur.
        /// true/false verilirse ayar tamamen GEÇERSİZ KILINIR (bkz. REST-197/167 - sayım onayı
        /// otoritedir, fiziksel gerçek bir ayara tabi olamaz).
        /// </param>
        /// <returns>
        /// Oluşturulan StockTransaction'lar - FEFO (bkz. REST-176) istenen miktarı birden fazla
        /// partiye bölebildiğinden, düşülen HER parti için ayrı bir satır (kendi BatchId'siyle)
        /// döner; toplam miktar bu listenin Quantity'lerinin toplamına eşittir.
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
            bool overrideBranchFreeze = false)
        {
            return ExecuteWithConcurrencyRetryAsync(
                ingredientId,
                () => ConsumeStockOnceAsync(ingredientId, quantity, unitCode, type, referenceNumber, notes, orderLineId, overrideAllowNegative, overrideBranchFreeze));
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
            bool overrideBranchFreeze = false)
        {
            var ingredient = await _ingredientRepository.GetAsync(ingredientId);

            // bkz. REST-209 - altı stok etkili akışın (mal kabul, manuel işlem, fire, transfer,
            // üretim) TEK merkezi noktası burası; her AppService'e ayrı bir kontrol dağıtılmaz.
            // İstisna (sayım onayının kendi Adjustment hareketleri) StockTransactionType'a göre
            // DEĞİL, açıkça geçilen overrideBranchFreeze ile sağlanır - aksi halde
            // StockTransactionAppService'in manuel "Düzeltme" ekranından da Adjustment tipi
            // seçilebildiğinden, type bazlı bir istisna izin bazlı bir bypass kapısı açardı.
            if (!overrideBranchFreeze)
            {
                await _branchOperationStateManager.EnsureStockOperationsAllowedAsync(ingredient.OrganizationUnitId);
                // bkz. REST-215 - iş günü açık değilken stok hareketi yazılamaz (AYNI istisna:
                // overrideBranchFreeze=true iken - ör. sayım onayının otoriter düzeltmesi - bu da atlanır).
                await _businessDayGuard.EnsureDayOpenAsync(ingredient.OrganizationUnitId);
            }

            var definition = await _definitionRepository.GetAsync(ingredient.IngredientDefinitionId);

            // bkz. REST-176 KARAR 2: SKT'si geçmiş partiler, bu ingredient'e her dokunulduğunda
            // (ilk iş burada) otomatik olarak Zayi'ye dönüştürülür - satış/mutfağa gönderme
            // REDDEDİLMEZ, yalnızca FEFO seçiminden ve CurrentStock'tan düşer. ingredient nesnesi
            // sweep sırasında güncellenip taze tutulur.
            ingredient = await SweepExpiredBatchesAsync(ingredient, definition);

            // Birim dönüşümü
            var quantityInBase = definition.ConvertToBaseUnit(quantity, unitCode);

            // overrideAllowNegative (bkz. REST-197/167): null iken ayardan okunur; true/false
            // verilirse ayar tamamen geçersiz kılınır - sayım onayı gibi otoriter çağrılar ayardan
            // bağımsız olarak negatif farkı yazabilmeli/yazamamalı.
            var allowNegativeStock = overrideAllowNegative ?? await IsNegativeStockAllowedAsync();

            // Stok yeterli mi kontrol (tenant negatif stoğa izin vermiyorsa) - sweep SONRASI
            // ingredient.CurrentStock üzerinden (bkz. StockBatch değişmezi: SUM(batches) ==
            // CurrentStock, dolayısıyla bu kontrol parti toplamıyla zaten tutarlı).
            if (!allowNegativeStock && ingredient.CurrentStock < quantityInBase)
            {
                throw new BusinessException(InventoryErrorCodes.InsufficientStock)
                    .WithData("IngredientName", definition.Name)
                    .WithData("Required", quantityInBase)
                    .WithData("Available", ingredient.CurrentStock)
                    .WithData("UnitCode", definition.BaseUnit.Code);
            }

            // FEFO (bkz. REST-176 KARAR 1): SKT'si en yakın parti ÖNCE, izlenmeyen kova EN SONA -
            // istenen miktar birden fazla partiye bölünebilir. Değerleme (UnitCost) partiden
            // BAĞIMSIZ - her zaman Ingredient.UnitCost ağırlıklı ortalaması.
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
                    ingredient.OrganizationUnitId, referenceNumber, orderLineId, notes, batch.Id));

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
                    ingredient.OrganizationUnitId, referenceNumber, orderLineId, notes, untrackedBatch.Id));
            }

            // Stok düşür (entity metodu kullan) - toplam üzerinden TEK seferde (partiler zaten
            // kendi payını yukarıda ayrı ayrı düşürdü).
            ingredient.AdjustStock(-quantityInBase, notes ?? $"Consumed via {type}", allowNegativeStock);

            // autoSave: Ingredient.ConcurrencyStamp üzerindeki çakışmayı (bkz. REST-76) ambient
            // Unit of Work'ün sonunu beklemeden HEMEN burada tetikler - böylece dışarıdaki retry
            // döngüsü AbpDbConcurrencyException'ı yakalayıp taze veriyle yeniden deneyebilir.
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
        /// <param name="unitCost">
        /// bkz. REST-197/2: bu değer BASE UNIT başına DEĞİL, <paramref name="unitCode"/> başınadır -
        /// tıpkı <paramref name="quantity"/> gibi. Metot ikisini de aynı birimden base unit'e KENDİSİ
        /// çevirir (bkz. IngredientDefinition.ConvertUnitCostToBaseUnit); çağıranın önceden
        /// dönüştürmesi GEREKMEZ (ve dönüştürülmüş bir değer geçmek çift çevrime yol açar).
        /// </param>
        /// <param name="overrideAllowNegative">bkz. ConsumeStockAsync'teki aynı parametre.</param>
        /// <param name="batchNumber">
        /// bkz. REST-176 - doluysa bu miktar, eşleşen (aynı IngredientId+BatchNumber+ExpirationDate)
        /// mevcut bir StockBatch'e (varsa) ya da yeni açılan bir partiye yazılır. Boşsa - ve
        /// <paramref name="expirationDate"/> de boşsa - ingredient'in İZLENMEYEN kovasına yazılır
        /// (bkz. StockBatch sınıf dokümanı). <paramref name="expirationDate"/> doluyken bu alan
        /// ZORUNLUDUR (bkz. InventoryErrorCodes.BatchNumberRequiredWhenExpirationDateSet).
        /// </param>
        /// <param name="expirationDate">bkz. <paramref name="batchNumber"/>.</param>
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
            bool overrideBranchFreeze = false)
        {
            if (expirationDate.HasValue && string.IsNullOrWhiteSpace(batchNumber))
            {
                throw new BusinessException(InventoryErrorCodes.BatchNumberRequiredWhenExpirationDateSet);
            }

            return ExecuteWithConcurrencyRetryAsync(
                ingredientId,
                () => AddStockOnceAsync(ingredientId, quantity, unitCode, type, unitCost, referenceNumber, notes, orderLineId, overrideAllowNegative, batchNumber, expirationDate, overrideBranchFreeze));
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
            bool overrideBranchFreeze = false)
        {
            var ingredient = await _ingredientRepository.GetAsync(ingredientId);

            // bkz. REST-209 - ConsumeStockOnceAsync'teki aynı merkezi guard, aynı gerekçeyle.
            if (!overrideBranchFreeze)
            {
                await _branchOperationStateManager.EnsureStockOperationsAllowedAsync(ingredient.OrganizationUnitId);
                await _businessDayGuard.EnsureDayOpenAsync(ingredient.OrganizationUnitId);
            }

            var definition = await _definitionRepository.GetAsync(ingredient.IngredientDefinitionId);

            // Birim dönüşümü
            var quantityInBase = definition.ConvertToBaseUnit(quantity, unitCode);

            // REST-197/2: unitCost, quantity ile AYNI unitCode'a göre verilir (ör. "10 koli @ 250 TL"
            // girildiğinde unitCost=250, unitCode="koli") - ingredient.UnitCost her zaman base unit
            // başına saklandığından, ağırlıklı ortalamaya girmeden ÖNCE burada base unit'e çevrilir.
            // Aksi halde (eski davranış) unitCost doğrudan base-unit-başına kabul edilir ve maliyet
            // dönüşüm katsayısı kadar yanlış hesaplanırdı.
            var unitCostInBase = unitCost.HasValue
                ? definition.ConvertUnitCostToBaseUnit(unitCost.Value, unitCode)
                : (decimal?)null;

            // Ağırlıklı ortalama maliyet, stok artırılmadan ÖNCEKİ miktar üzerinden hesaplanmalı;
            // aksi halde quantityInBase hem eski (güncellenmiş) stokta hem de ayrıca eklenen
            // kısımda olmak üzere iki kez sayılır ve yeni birim maliyet olması gerekenden yüksek çıkar.
            // Her retry denemesi bu değeri TAZE ingredient'ten yeniden okuduğundan (bkz. AddStockAsync),
            // çakışma sonrası da hesap tutarlı kalır.
            var stockBeforeAdd = ingredient.CurrentStock;

            // overrideAllowNegative (bkz. REST-197/3): null iken ayardan okunur.
            var allowNegativeStock = overrideAllowNegative ?? await IsNegativeStockAllowedAsync();

            // Stok artır
            ingredient.AdjustStock(quantityInBase, notes ?? $"Added via {type}", allowNegativeStock);

            // Maliyet güncelleme - Purchase (alış), Transfer (bkz. REST-172, maliyet taşıma) VE
            // Production (bkz. REST-175 - ara ürünün maliyeti üretim maliyetinden hesaplanır) için.
            // Diğer tipler (Sale/Adjustment/Waste/Return) unitCost'u zaten hiç geçmiyor.
            decimal? costHistoryOldUnitCost = null;
            decimal? costHistoryNewUnitCost = null;

            if (unitCostInBase.HasValue && (type == StockTransactionType.Purchase || type == StockTransactionType.Transfer || type == StockTransactionType.Production))
            {
                decimal newUnitCost;

                if (stockBeforeAdd < 0)
                {
                    // REST-159: negatif başlangıç stoğunda ağırlıklı ortalama formülü anlamsız
                    // (hatta negatif/dengesiz) bir birim maliyet üretebilir - bu durumda ortalama
                    // alınmaz, doğrudan yeni alış fiyatı maliyet kabul edilir. Bu aynı zamanda
                    // stockBeforeAdd >= 0 iken teorik olarak imkansız olan CurrentStock == 0'a
                    // bölme senaryosunu da (stockBeforeAdd negatif ve quantityInBase'i tam
                    // sıfırlıyorsa) bertaraf eder.
                    newUnitCost = unitCostInBase.Value;
                }
                else
                {
                    // Basit ortalama maliyet hesabı (ileride FIFO/LIFO eklenebilir)
                    var totalValue = (stockBeforeAdd * ingredient.UnitCost) +
                                     (quantityInBase * unitCostInBase.Value);
                    newUnitCost = totalValue / ingredient.CurrentStock;
                }

                // bkz. REST-178 - senkron/ucuz maliyet geçmişi: yalnızca gerçek bir değişiklik varsa
                // yazılır (ör. ağırlıklı ortalama tesadüfen aynı değeri üretebilir). Kayıt BİLEREK
                // ingredient güncellemesi (aşağıdaki autoSave:true) BAŞARILI olduktan SONRA yazılır -
                // aksi halde retry mekanizması (bkz. ExecuteWithConcurrencyRetryAsync) bu INSERT'ü
                // izlemediğinden, başarısız bir deneme sonrası tekrar denemede AYNI context'te hâlâ
                // "Added" olarak takip edilen ESKİ history nesnesi tekrar eklenmeye çalışılır (bkz.
                // AbpDbConcurrencyException sonrası yeniden deneme - iki farklı GUID'li satır/aynı ID
                // çakışması riski).
                var oldUnitCost = ingredient.UnitCost;
                ingredient.SetUnitCost(newUnitCost, ingredient.Currency);

                if (oldUnitCost != newUnitCost)
                {
                    costHistoryOldUnitCost = oldUnitCost;
                    costHistoryNewUnitCost = newUnitCost;
                }
            }

            // autoSave: Ingredient.ConcurrencyStamp üzerindeki çakışmayı (bkz. REST-76) ambient
            // Unit of Work'ün sonunu beklemeden HEMEN burada tetikler.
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

            // bkz. REST-176: eklenen miktar, parti no/SKT doluysa kendi partisine, boşsa
            // izlenmeyen kovaya yazılır - StockBatch değişmezi (SUM(batches) == CurrentStock)
            // böylece her giriş hareketinde de korunur.
            var batch = await GetOrCreateBatchAsync(ingredient, batchNumber, expirationDate);
            batch.Increase(quantityInBase);
            await _stockBatchRepository.UpdateAsync(batch, autoSave: true);

            // Transaction kaydı - notes kalıcı olarak saklanır (bkz. REST-197/1); UnitCost her zaman
            // base-unit-başına (bkz. yukarısı) kaydedilir, tıpkı ConsumeStockOnceAsync'teki gibi.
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
                batch.Id
            );

            await _stockTransactionRepository.InsertAsync(transaction, autoSave: true);

            return transaction;
        }

        /// <summary>
        /// bkz. REST-196 - tedarikçiye iade: stok ÇIKIŞI yazar ama ConsumeStockAsync'ten İKİ
        /// önemli noktada FARKLIDIR: (1) değerleme İADE ANINDAKİ Ingredient.UnitCost ağırlıklı
        /// ortalaması DEĞİL, çağıranın verdiği <paramref name="unitCostAtReceipt"/> (malın kabul
        /// edildiği fiyat) üzerindendir; (2) Ingredient.UnitCost, bu iadeyi yansıtacak şekilde
        /// AddStockAsync'in ağırlıklı ortalama formülünün TERSİ ile yeniden hesaplanır (aksi halde
        /// ortalama maliyet, artık depoda olmayan bu malın değerini taşımaya devam ederdi).
        /// StockBatch fiziksel/SKT izi İÇİN kullanılır (bkz. StockBatch KARAR 1 - değerleme birimi
        /// DEĞİLDİR), FEFO ile düşülür - tıpkı ConsumeStockAsync gibi.
        /// </summary>
        public Task<StockTransaction> ReturnStockToSupplierAsync(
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

        private async Task<StockTransaction> ReturnStockToSupplierOnceAsync(
            Guid ingredientId,
            decimal quantity,
            string unitCode,
            decimal unitCostAtReceipt,
            string? referenceNumber,
            string? notes,
            bool overrideBranchFreeze)
        {
            var ingredient = await _ingredientRepository.GetAsync(ingredientId);

            // bkz. REST-209 - diğer beş stok-etkili akışla (mal kabul, manuel işlem, fire, transfer,
            // üretim) AYNI merkezi guard.
            if (!overrideBranchFreeze)
            {
                await _branchOperationStateManager.EnsureStockOperationsAllowedAsync(ingredient.OrganizationUnitId);
                await _businessDayGuard.EnsureDayOpenAsync(ingredient.OrganizationUnitId);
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

            // bkz. REST-196 - AddStockOnceAsync'in ağırlıklı ortalama formülünün TERSİ: stok
            // düşürülmeden ÖNCEKİ toplam değerden, iade edilen miktarın KABUL FİYATIYLA değeri
            // çıkarılır, kalan yeni toplam stoğa bölünür. Kalan stok <= 0 ise (tüm stok veya fazlası
            // iade ediliyor) ortalama anlamsız kalır - AddStockOnceAsync'in negatif-başlangıç
            // istisnasıyla simetrik olarak mevcut UnitCost korunur.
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

            // bkz. REST-176 KARAR 1: FEFO ile düşülür - ConsumeStockOnceAsync ile AYNI mantık,
            // yalnızca değerleme (yukarısı) ve StockTransactionType farklı.
            var remaining = quantityInBase;
            Guid? lastBatchId = null;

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
                lastBatchId = batch.Id;
                remaining -= drawn;
            }

            if (remaining > 0)
            {
                var untrackedBatch = await GetOrCreateBatchAsync(ingredient, batchNumber: null, expirationDate: null);
                untrackedBatch.Decrease(remaining);
                await _stockBatchRepository.UpdateAsync(untrackedBatch, autoSave: true);
                lastBatchId = untrackedBatch.Id;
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

            var transaction = new StockTransaction(
                GuidGenerator.Create(),
                ingredientId,
                -quantityInBase,
                StockTransactionType.SupplierReturn,
                unitCostAtReceiptInBase,
                ingredient.OrganizationUnitId,
                referenceNumber,
                orderLineId: null,
                notes,
                lastBatchId);

            await _stockTransactionRepository.InsertAsync(transaction, autoSave: true);

            return transaction;
        }

        /// <summary>
        /// Bir ingredient için verilen parti no + SKT'ye (ikisi de null ise İZLENMEYEN KOVAYA) tam
        /// eşleşen partiyi bulur; yoksa (miktarı 0 olarak) yeni bir StockBatch açar (bkz. REST-176 -
        /// StockBatch sınıf dokümanındaki "izlenmeyen kova" kuralı). Aynı parti no + SKT ile tekrar
        /// mal kabul edildiğinde YENİ bir satır AÇMAZ, mevcut olanı büyütür - FEFO listesinin
        /// gereksiz yere çoğalmaması için.
        /// </summary>
        private async Task<StockBatch> GetOrCreateBatchAsync(Ingredient ingredient, string? batchNumber, DateTime? expirationDate)
        {
            var existing = await _stockBatchRepository.FindAsync(ingredient.Id, batchNumber, expirationDate);
            if (existing != null)
            {
                return existing;
            }

            var batch = new StockBatch(
                GuidGenerator.Create(), ingredient.Id, ingredient.OrganizationUnitId, batchNumber, expirationDate, Clock.Now);

            await _stockBatchRepository.InsertAsync(batch, autoSave: true);

            return batch;
        }

        /// <summary>
        /// bkz. REST-176 KARAR 2: SKT'si geçmiş ama hâlâ kalan miktarı olan partileri bulur, her
        /// birini otomatik bir Zayi hareketiyle sıfırlar. Kullanıcı onayı GEREKMEZ - bir arka plan
        /// zamanlayıcı da yoktur (kod tabanında hiç background job altyapısı yok); bunun yerine bu
        /// ingredient'e her DOKUNULDUĞUNDA (ConsumeStockAsync'in başında) çalışır, "bir sonraki
        /// dokunuşta otomatik zayi'ye dönüşür" davranışını sağlar. Güncel ingredient'i döner (stok
        /// sweep sırasında değişmiş olabilir).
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

                // overrideAllowNegative: true - bkz. StockCount.Approve ile aynı gerekçe: bu
                // otomatik düşüm otoriterdir (fiziksel gerçek - parti gerçekten süresi geçmiş),
                // AllowNegativeStock ayarına tabi olamaz.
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
                    batchId: batch.Id);

                await _stockTransactionRepository.InsertAsync(transaction, autoSave: true);
            }

            await _ingredientRepository.UpdateAsync(ingredient, autoSave: true);

            return ingredient;
        }

        /// <summary>
        /// Bir şubede SKT'si verilen gün sayısı içinde (veya zaten geçmiş - bkz. IStockBatchRepository.
        /// GetExpiringAsync dokümanı) olan partiler - "yaklaşan/geçen SKT" uyarı listesi (bkz.
        /// REST-176). Salt görünürlük amaçlıdır; SKT'si zaten geçmiş partiler bir sonraki tüketimde
        /// otomatik zayi'ye dönüşür (bkz. SweepExpiredBatchesAsync), bu liste onu BEKLEMEDEN de
        /// görünür olmasını sağlar.
        /// </summary>
        public Task<List<StockBatch>> GetExpiringBatchesAsync(Guid organizationUnitId, int withinDays)
        {
            var threshold = Clock.Now.Date.AddDays(withinDays);
            return _stockBatchRepository.GetExpiringAsync(organizationUnitId, threshold);
        }

        /// <summary>
        /// REST-76: ConsumeStockAsync/AddStockAsync'in paylaştığı merkezi retry mekanizması.
        /// AbpDbConcurrencyException'ı yakalayıp çakışan entry'leri taze veriyle yeniden yükler
        /// (bkz. ReloadConflictingEntriesAsync) ve verilen işlemi baştan çalıştırır; deneme sayısı
        /// MaxConcurrencyRetryCount'u aşarsa temiz bir BusinessException fırlatır.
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
        /// AbpDbContext.SaveChangesAsync, ham DbUpdateConcurrencyException'ı yakalayıp
        /// Volo.Abp.Data.AbpDbConcurrencyException(message, ex) şeklinde InnerException olarak
        /// sarıp yeniden fırlatıyor - bu yüzden EntityEntry listesine InnerException üzerinden
        /// erişiyoruz. Her entry veritabanındaki GÜNCEL değerlerle (ConcurrencyStamp dahil) yeniden
        /// yükleniyor - böylece çağıran taraf ingredient'i tekrar GetAsync ile çektiğinde artık
        /// taze veriyi görür ve iş mantığını ondan itibaren güvenle yeniden çalıştırabilir.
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
        /// O anki (ambient) şubede verilen tanım için stok kaydını getirir; yoksa sıfır stoklu
        /// olarak otomatik oluşturur. Bu sayede bir reçetede tanımlı ama şubede henüz hiç
        /// stoklanmamış bir malzeme, ilk stok hareketiyle (alış, düzeltme, hatta satış/fire -
        /// bu durumda doğal olarak InsufficientStock ile reddedilir) şubeye bağlanabilir.
        /// </summary>
        public Task<Ingredient> GetOrCreateIngredientAsync(Guid ingredientDefinitionId)
        {
            var organizationUnitId = OrganizationUnitContextGuard.GetRequiredCurrentOrganizationUnitId(_currentOu);
            return GetOrCreateIngredientAsync(ingredientDefinitionId, organizationUnitId);
        }

        /// <summary>
        /// Ambient (o anki HTTP isteğinin) şubesi yerine EXPLICIT bir şube için stok kaydını
        /// getirir/oluşturur - event handler gibi ambient organization unit context'i olmayan
        /// çağrı yerleri için (bkz. Order modülünün OrganizationUnitId parametresini her yerde
        /// açıkça geçmesiyle aynı desen; REST-104 - OrderCompletedEventHandler).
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

            var ingredient = new Ingredient(GuidGenerator.Create(), ingredientDefinitionId, unitCost: 0)
            {
                OrganizationUnitId = organizationUnitId
            };

            // autoSave: true - çağıranlar (bkz. StockTransactionAppService) genellikle bu Id'yi
            // hemen ayrı bir GetAsync ile tekrar okuyor (AddStockAsync/ConsumeStockAsync); satır
            // DB'ye yazılmadan bu sorgu EntityNotFoundException fırlatır.
            await _ingredientRepository.InsertAsync(ingredient, autoSave: true);

            return ingredient;
        }

        /// <summary>
        /// Tüketim sayılan hareket tipleri (bkz. REST-161). Açık beyaz liste - "negatif olan her
        /// hareket" mantığı BİLEREK kullanılmıyor: Transfer (bkz. REST-147/170) yer değiştirmedir,
        /// tüketim değildir - kaynak şubede düşer ama hedef şubede aynı miktar geri görünür, net
        /// tüketim sıfırdır; Adjustment (sayım farkı) kayıt dışı tüketimi temsil edebilir ama tarihi
        /// belirsizdir, günlük hız hesabını çarpıtmaması için dışlanır (fark analizi REST-146'nın işi).
        /// </summary>
        private static readonly StockTransactionType[] ConsumptionTransactionTypes =
        {
            StockTransactionType.Sale, StockTransactionType.Waste
        };

        /// <summary>
        /// Son lookbackDays gün içindeki Sale+Waste hareketlerinden, ingredient başına günlük
        /// ortalama tüketim hızını (BaseUnit/gün) hesaplar (bkz. REST-161).
        ///
        /// KRİTİK - İŞARETLİ toplam kullanılır, mutlak değer DEĞİL: Zayi yeniden sınıflandırması
        /// (REST-137) append-only ters kayıt çifti oluşturur (ör. Sale -250, Sale +250, Waste -250
        /// aynı 250g'lık tüketim için) - mutlak değer toplanırsa gerçeğin katları çıkar. İşaretli
        /// toplamın negatifi (çıkışlar negatif saklandığı için) doğru sonucu verir: -(-250) = 250.
        ///
        /// Hiç hareketi olmayan ingredient için 0 döner, hata vermez.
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
