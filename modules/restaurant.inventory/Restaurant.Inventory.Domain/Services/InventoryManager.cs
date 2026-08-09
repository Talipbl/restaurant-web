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
        private readonly ICurrentOrganizationUnit _currentOu;
        private readonly ISettingProvider _settingProvider;

        public InventoryManager(
            IIngredientRepository ingredientRepository,
            IRepository<IngredientDefinition, Guid> definitionRepository,
            IStockTransactionRepository stockTransactionRepository,
            ICurrentOrganizationUnit currentOu,
            ISettingProvider settingProvider)
        {
            _ingredientRepository = ingredientRepository;
            _definitionRepository = definitionRepository;
            _stockTransactionRepository = stockTransactionRepository;
            _currentOu = currentOu;
            _settingProvider = settingProvider;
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
        /// <returns>Oluşturulan StockTransaction</returns>
        public Task<StockTransaction> ConsumeStockAsync(
            Guid ingredientId,
            decimal quantity,
            string unitCode,
            StockTransactionType type,
            string? referenceNumber = null,
            string? notes = null,
            int? orderLineId = null,
            bool? overrideAllowNegative = null)
        {
            return ExecuteWithConcurrencyRetryAsync(
                ingredientId,
                () => ConsumeStockOnceAsync(ingredientId, quantity, unitCode, type, referenceNumber, notes, orderLineId, overrideAllowNegative));
        }

        private async Task<StockTransaction> ConsumeStockOnceAsync(
            Guid ingredientId,
            decimal quantity,
            string unitCode,
            StockTransactionType type,
            string? referenceNumber,
            string? notes,
            int? orderLineId = null,
            bool? overrideAllowNegative = null)
        {
            var ingredient = await _ingredientRepository.GetAsync(ingredientId);
            var definition = await _definitionRepository.GetAsync(ingredient.IngredientDefinitionId);

            // Birim dönüşümü
            var quantityInBase = definition.ConvertToBaseUnit(quantity, unitCode);

            // overrideAllowNegative (bkz. REST-197/167): null iken ayardan okunur; true/false
            // verilirse ayar tamamen geçersiz kılınır - sayım onayı gibi otoriter çağrılar ayardan
            // bağımsız olarak negatif farkı yazabilmeli/yazamamalı.
            var allowNegativeStock = overrideAllowNegative ?? await IsNegativeStockAllowedAsync();

            // Stok yeterli mi kontrol (tenant negatif stoğa izin vermiyorsa)
            if (!allowNegativeStock && ingredient.CurrentStock < quantityInBase)
            {
                throw new BusinessException(InventoryErrorCodes.InsufficientStock)
                    .WithData("IngredientName", definition.Name)
                    .WithData("Required", quantityInBase)
                    .WithData("Available", ingredient.CurrentStock)
                    .WithData("UnitCode", definition.BaseUnit.Code);
            }

            // Stok düşür (entity metodu kullan)
            ingredient.AdjustStock(-quantityInBase, notes ?? $"Consumed via {type}", allowNegativeStock);

            // autoSave: Ingredient.ConcurrencyStamp üzerindeki çakışmayı (bkz. REST-76) ambient
            // Unit of Work'ün sonunu beklemeden HEMEN burada tetikler - böylece dışarıdaki retry
            // döngüsü AbpDbConcurrencyException'ı yakalayıp taze veriyle yeniden deneyebilir.
            await _ingredientRepository.UpdateAsync(ingredient, autoSave: true);

            // Transaction kaydı oluştur - notes burada da (Ingredient.AdjustStock'un reason
            // argümanından AYRI olarak) kalıcı olarak saklanır (bkz. REST-197/1).
            var transaction = new StockTransaction(
                GuidGenerator.Create(),
                ingredientId,
                -quantityInBase, // Negatif (çıkış)
                type,
                ingredient.UnitCost,
                ingredient.OrganizationUnitId,
                referenceNumber,
                orderLineId,
                notes
            );

            await _stockTransactionRepository.InsertAsync(transaction, autoSave: true);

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
        /// <param name="unitCost">
        /// bkz. REST-197/2: bu değer BASE UNIT başına DEĞİL, <paramref name="unitCode"/> başınadır -
        /// tıpkı <paramref name="quantity"/> gibi. Metot ikisini de aynı birimden base unit'e KENDİSİ
        /// çevirir (bkz. IngredientDefinition.ConvertUnitCostToBaseUnit); çağıranın önceden
        /// dönüştürmesi GEREKMEZ (ve dönüştürülmüş bir değer geçmek çift çevrime yol açar).
        /// </param>
        /// <param name="overrideAllowNegative">bkz. ConsumeStockAsync'teki aynı parametre.</param>
        public Task<StockTransaction> AddStockAsync(
            Guid ingredientId,
            decimal quantity,
            string unitCode,
            StockTransactionType type,
            decimal? unitCost = null,
            string? referenceNumber = null,
            string? notes = null,
            int? orderLineId = null,
            bool? overrideAllowNegative = null)
        {
            return ExecuteWithConcurrencyRetryAsync(
                ingredientId,
                () => AddStockOnceAsync(ingredientId, quantity, unitCode, type, unitCost, referenceNumber, notes, orderLineId, overrideAllowNegative));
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
            bool? overrideAllowNegative = null)
        {
            var ingredient = await _ingredientRepository.GetAsync(ingredientId);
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

                ingredient.SetUnitCost(newUnitCost, ingredient.Currency);
            }

            // autoSave: Ingredient.ConcurrencyStamp üzerindeki çakışmayı (bkz. REST-76) ambient
            // Unit of Work'ün sonunu beklemeden HEMEN burada tetikler.
            await _ingredientRepository.UpdateAsync(ingredient, autoSave: true);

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
                notes
            );

            await _stockTransactionRepository.InsertAsync(transaction, autoSave: true);

            return transaction;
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
