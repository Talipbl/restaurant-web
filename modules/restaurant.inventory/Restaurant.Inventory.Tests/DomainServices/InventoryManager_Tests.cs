using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Restaurant.Inventory.Entities;
using Restaurant.Inventory.EntityFrameworkCore;
using Restaurant.Inventory.Services;
using Restaurant.Inventory.Settings;
using Restaurant.Shared.Data;
using Restaurant.Shared.Enums;
using Restaurant.Shared.Organizations;
using Shouldly;
using Volo.Abp;
using Volo.Abp.Data;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.EntityFrameworkCore;
using Volo.Abp.SettingManagement;
using Volo.Abp.Timing;
using Volo.Abp.Uow;
using Xunit;

namespace Restaurant.Inventory.Tests.DomainServices;

/// <summary>
/// InventoryManager'daki ConsumeStockAsync/AddStockAsync/GetLowStockIngredientsAsync metotları
/// tam işlevsel, ancak hiçbir AppService/Controller bunları dışarı açmıyor - bu yüzden sistemde
/// stok girişi/çıkışı için API üzerinden erişilebilir bir yol yok. Bu testler yine de domain
/// servisin kendi doğruluğunu (ve bilinen hesaplama hatasını) doğruluyor.
/// </summary>
public class InventoryManager_Tests : InventoryIntegrationTestBase
{
    private readonly InventoryManager _inventoryManager;
    private readonly IRepository<Ingredient, Guid> _ingredientRepository;
    private readonly IRepository<IngredientDefinition, Guid> _definitionRepository;
    private readonly IRepository<StockTransaction, Guid> _stockTransactionRepository;
    private readonly ICurrentOrganizationUnit _currentOu;
    private readonly ISettingManager _settingManager;
    private readonly IDbContextProvider<InventoryDbContext> _dbContextProvider;
    private readonly IUnitOfWorkManager _unitOfWorkManager;
    private readonly IClock _clock;
    private readonly BranchOperationStateManager _branchOperationStateManager;

    public InventoryManager_Tests()
    {
        _inventoryManager = GetRequiredService<InventoryManager>();
        _ingredientRepository = GetRequiredService<IRepository<Ingredient, Guid>>();
        _definitionRepository = GetRequiredService<IRepository<IngredientDefinition, Guid>>();
        _stockTransactionRepository = GetRequiredService<IRepository<StockTransaction, Guid>>();
        _currentOu = GetRequiredService<ICurrentOrganizationUnit>();
        _settingManager = GetRequiredService<ISettingManager>();
        _dbContextProvider = GetRequiredService<IDbContextProvider<InventoryDbContext>>();
        _unitOfWorkManager = GetRequiredService<IUnitOfWorkManager>();
        _clock = GetRequiredService<IClock>();
        _branchOperationStateManager = GetRequiredService<BranchOperationStateManager>();
    }

    /// <summary>Bir ingredient için, geçmişte belirli bir günde oluşmuş bir stok hareketi üretir (bkz. REST-161 testleri).</summary>
    private async Task SeedTransactionAsync(Ingredient ingredient, decimal quantity, StockTransactionType type, int daysAgo)
    {
        var transaction = new StockTransaction(
            Guid.NewGuid(), ingredient.Id, quantity, type, unitCost: 0, organizationUnitId: ingredient.OrganizationUnitId);

        transaction.CreationTime = _clock.Now.Date.AddDays(-daysAgo);

        await _stockTransactionRepository.InsertAsync(transaction, autoSave: true);
    }

    /// <summary>
    /// REST-76 eşzamanlılık testleri, entity'nin izlenen ConcurrencyStamp/OriginalValues'ını elle
    /// bozabilmek için ambient Unit of Work'ün kullandığı gerçek InventoryDbContext'e erişmeli.
    /// </summary>
    private async Task<InventoryDbContext> GetDbContextAsync()
    {
        return await _dbContextProvider.GetDbContextAsync();
    }

    [Fact]
    public async Task Should_Add_Stock_And_Create_Transaction()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var ingredient = await CreateTestIngredientAsync(initialStock: 0, unitCost: 10m);

            var transaction = await _inventoryManager.AddStockAsync(
                ingredient.Id, quantity: 50, unitCode: "kg", type: StockTransactionType.Purchase);

            transaction.Quantity.ShouldBe(50m);

            var reloaded = await _ingredientRepository.GetAsync(ingredient.Id);
            reloaded.CurrentStock.ShouldBe(50m);
        });
    }

    [Fact]
    public async Task Should_Set_OrganizationUnitId_On_Transaction_From_Ingredient()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var organizationUnitId = Guid.NewGuid();
            var ingredient = await CreateTestIngredientAsync(initialStock: 100, unitCost: 10m, organizationUnitId: organizationUnitId);

            var addTransaction = await _inventoryManager.AddStockAsync(
                ingredient.Id, quantity: 50, unitCode: "kg", type: StockTransactionType.Purchase);

            addTransaction.OrganizationUnitId.ShouldBe(organizationUnitId);

            var consumeTransaction = (await _inventoryManager.ConsumeStockAsync(
                ingredient.Id, quantity: 30, unitCode: "kg", type: StockTransactionType.Sale)).Single();

            consumeTransaction.OrganizationUnitId.ShouldBe(organizationUnitId);
        });
    }

    [Fact]
    public async Task Should_Consume_Stock_And_Create_Transaction()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var ingredient = await CreateTestIngredientAsync(initialStock: 100, unitCost: 10m);

            var transaction = (await _inventoryManager.ConsumeStockAsync(
                ingredient.Id, quantity: 30, unitCode: "kg", type: StockTransactionType.Sale)).Single();

            transaction.Quantity.ShouldBe(-30m);

            var reloaded = await _ingredientRepository.GetAsync(ingredient.Id);
            reloaded.CurrentStock.ShouldBe(70m);
        });
    }

    /// <summary>
    /// REST-197(1): Notes parametresi StockTransaction'a kalıcı olarak yazılmalı - önceden
    /// yalnızca Ingredient.AdjustStock'un (kalıcı olmayan) reason argümanı olarak kullanılıp
    /// atılıyordu, StockTransaction.Notes her zaman NULL kalıyordu.
    /// </summary>
    [Fact]
    public async Task Should_Persist_Notes_On_Both_Add_And_Consume()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var ingredient = await CreateTestIngredientAsync(initialStock: 100, unitCost: 10m);

            var addTransaction = await _inventoryManager.AddStockAsync(
                ingredient.Id, quantity: 10, unitCode: "kg", type: StockTransactionType.Purchase,
                notes: "İrsaliye notu");

            var consumeTransaction = (await _inventoryManager.ConsumeStockAsync(
                ingredient.Id, quantity: 5, unitCode: "kg", type: StockTransactionType.Sale,
                notes: "Fire açıklaması")).Single();

            addTransaction.Notes.ShouldBe("İrsaliye notu");
            consumeTransaction.Notes.ShouldBe("Fire açıklaması");

            var reloadedAdd = await _stockTransactionRepository.GetAsync(addTransaction.Id);
            var reloadedConsume = await _stockTransactionRepository.GetAsync(consumeTransaction.Id);
            reloadedAdd.Notes.ShouldBe("İrsaliye notu");
            reloadedConsume.Notes.ShouldBe("Fire açıklaması");
        });
    }

    [Fact]
    public async Task Should_Throw_When_Consuming_More_Than_Available_Stock()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var ingredient = await CreateTestIngredientAsync(initialStock: 10, unitCost: 10m);

            var exception = await Assert.ThrowsAsync<BusinessException>(async () =>
            {
                await _inventoryManager.ConsumeStockAsync(
                    ingredient.Id, quantity: 20, unitCode: "kg", type: StockTransactionType.Sale);
            });

            exception.Code.ShouldBe("Inventory:InsufficientStock");
        });
    }

    /// <summary>
    /// REST-167/197(3): sayım onayı otoritedir, AllowNegativeStock ayarına tabi olamaz -
    /// overrideAllowNegative:true, ayar kapalıyken (varsayılan) bile InsufficientStock
    /// fırlatılmasını engellemeli ve stoğun negatife düşmesine izin vermeli.
    /// </summary>
    [Fact]
    public async Task Should_Override_To_Allow_Negative_Stock_When_Requested()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var ingredient = await CreateTestIngredientAsync(initialStock: 10, unitCost: 10m);

            var transaction = (await _inventoryManager.ConsumeStockAsync(
                ingredient.Id, quantity: 20, unitCode: "kg", type: StockTransactionType.Adjustment,
                overrideAllowNegative: true)).Single();

            transaction.Quantity.ShouldBe(-20m);

            var reloaded = await _ingredientRepository.GetAsync(ingredient.Id);
            reloaded.CurrentStock.ShouldBe(-10m);
        });
    }

    /// <summary>
    /// REST-197(3): overrideAllowNegative TRI-STATE'tir (bool? overrideAllowNegative), bool
    /// DEĞİL - null iken ayardan okunur ama false/true verilirse ayarı TAMAMEN geçersiz kılar.
    /// Burada AllowNegativeStock ayarı AÇIKKEN bile overrideAllowNegative:false ile tüketim
    /// reddedilebilmeli - eski bool bypassStockSufficiencyCheck (yalnızca zorla-izin-ver) bunu
    /// hiç ifade edemiyordu.
    /// </summary>
    [Fact]
    public async Task Should_Override_To_Disallow_Negative_Stock_Even_When_Setting_Allows_It()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            await _settingManager.SetForCurrentTenantAsync(InventorySettings.AllowNegativeStock, "true");
        });

        try
        {
            await WithUnitOfWorkAsync(async () =>
            {
                var ingredient = await CreateTestIngredientAsync(initialStock: 10, unitCost: 10m);

                var exception = await Assert.ThrowsAsync<BusinessException>(async () =>
                {
                    await _inventoryManager.ConsumeStockAsync(
                        ingredient.Id, quantity: 20, unitCode: "kg", type: StockTransactionType.Sale,
                        overrideAllowNegative: false);
                });

                exception.Code.ShouldBe("Inventory:InsufficientStock");

                var reloaded = await _ingredientRepository.GetAsync(ingredient.Id);
                reloaded.CurrentStock.ShouldBe(10m);
            });
        }
        finally
        {
            await WithUnitOfWorkAsync(async () =>
            {
                await _settingManager.SetForCurrentTenantAsync(InventorySettings.AllowNegativeStock, "false");
            });
        }
    }

    /// <summary>
    /// REST-197(3): AddStockAsync tarafında da aynı tri-state override desteklenmeli.
    /// AllowNegativeStock ayarı AÇIK olsa dahi overrideAllowNegative:false, ayarı geçersiz kılıp
    /// (stok hâlâ negatif kalacaksa) reddi zorlayabilmeli - eski bool bypassStockSufficiencyCheck
    /// bu yönde (zorla-reddet) hiç kullanılamıyordu, yalnızca AddStockAsync'te hiç yoktu.
    /// </summary>
    [Fact]
    public async Task Should_Override_AllowNegative_On_AddStockAsync_Too()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            await _settingManager.SetForCurrentTenantAsync(InventorySettings.AllowNegativeStock, "true");
        });

        try
        {
            await WithUnitOfWorkAsync(async () =>
            {
                var ingredient = await CreateTestIngredientAsync(initialStock: 0, unitCost: 10m);

                // Stoğu negatife çek (AllowNegativeStock açıkken yapılmış bir satış senaryosu).
                ingredient.AdjustStock(-20m, "negative start for test", allowNegative: true);
                await _ingredientRepository.UpdateAsync(ingredient, autoSave: true);

                // Eklenen 5 birim stoğu hâlâ negatifte (-15) bırakıyor - ayar AÇIK olsa da
                // overrideAllowNegative:false bunu reddetmeye zorlamalı.
                var exception = await Assert.ThrowsAsync<InvalidOperationException>(async () =>
                {
                    await _inventoryManager.AddStockAsync(
                        ingredient.Id, quantity: 5, unitCode: "kg", type: StockTransactionType.Purchase,
                        unitCost: 50m, overrideAllowNegative: false);
                });

                exception.Message.ShouldContain("negative");
            });
        }
        finally
        {
            await WithUnitOfWorkAsync(async () =>
            {
                await _settingManager.SetForCurrentTenantAsync(InventorySettings.AllowNegativeStock, "false");
            });
        }
    }

    /// <summary>
    /// REST-74: InventorySettings.AllowNegativeStock "true" iken ConsumeStockAsync artık
    /// InsufficientStock fırlatmıyor, stok negatife düşebiliyor.
    /// </summary>
    [Fact]
    public async Task Should_Allow_Negative_Stock_When_Setting_Enabled()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            await _settingManager.SetForCurrentTenantAsync(InventorySettings.AllowNegativeStock, "true");
        });

        try
        {
            await WithUnitOfWorkAsync(async () =>
            {
                var ingredient = await CreateTestIngredientAsync(initialStock: 10, unitCost: 10m);

                var transaction = (await _inventoryManager.ConsumeStockAsync(
                    ingredient.Id, quantity: 30, unitCode: "kg", type: StockTransactionType.Sale)).Single();

                transaction.Quantity.ShouldBe(-30m);

                var reloaded = await _ingredientRepository.GetAsync(ingredient.Id);
                reloaded.CurrentStock.ShouldBe(-20m);
            });
        }
        finally
        {
            await WithUnitOfWorkAsync(async () =>
            {
                await _settingManager.SetForCurrentTenantAsync(InventorySettings.AllowNegativeStock, "false");
            });
        }
    }

    [Fact]
    public async Task Should_Get_Low_Stock_Ingredients()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var lowStock = await CreateTestIngredientAsync(initialStock: 5, unitCost: 1m, reorderPoint: 10);
            await CreateTestIngredientAsync(initialStock: 50, unitCost: 1m, reorderPoint: 10);

            var result = await _inventoryManager.GetLowStockIngredientsAsync();

            result.ShouldContain(i => i.Id == lowStock.Id);
        });
    }

    /// <summary>
    /// Ağırlıklı ortalama maliyet stok artırılmadan ÖNCEKİ miktar (stockBeforeAdd) üzerinden
    /// hesaplanıyor (bkz. AddStockAsync), bu yüzden doğru sonuç veriyor: (100*10 + 50*20) / 150 = 13.33.
    /// </summary>
    [Fact]
    public async Task Should_Calculate_Weighted_Average_Cost_Correctly_On_Purchase()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var ingredient = await CreateTestIngredientAsync(initialStock: 100, unitCost: 10m);

            await _inventoryManager.AddStockAsync(
                ingredient.Id,
                quantity: 50,
                unitCode: "kg",
                type: StockTransactionType.Purchase,
                unitCost: 20m);

            var reloaded = await _ingredientRepository.GetAsync(ingredient.Id);
            Math.Round(reloaded.UnitCost, 2).ShouldBe(13.33m);
        });
    }

    /// <summary>
    /// REST-197(2): unitCost, quantity ile AYNI unitCode'a göre verilir - "10 koli @ 250 TL/koli"
    /// girildiğinde (1 koli = 25 kg), gerçek birim maliyet 250/25 = 10 TL/kg olmalı, 250 TL/kg
    /// DEĞİL (eski hatalı davranış, unitCost'u hiç çevirmeden doğrudan base-unit-başına kabul
    /// ederdi - dönüşüm katsayısı kadar yanlış sonuç verirdi).
    /// </summary>
    [Fact]
    public async Task Should_Convert_UnitCost_From_Purchase_Unit_To_Base_Unit_On_Purchase()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var baseUnit = new UnitOfMeasure("kg", "Kilogram", UnitType.Weight);
            var definition = new IngredientDefinition(
                Guid.NewGuid(), "Un (Koli)", $"ING-{Guid.NewGuid():N}".Substring(0, 15), baseUnit);
            definition.AddUnitConversion(new UnitOfMeasure("box", "25 kg Koli", UnitType.Weight), conversionFactor: 25, isForPurchase: true);
            await _definitionRepository.InsertAsync(definition, autoSave: true);

            var ingredient = new Ingredient(Guid.NewGuid(), definition.Id, unitCost: 0, currency: "TRY");
            await _ingredientRepository.InsertAsync(ingredient, autoSave: true);

            // 10 koli @ 250 TL/koli = 250 kg toplam, 2500 TL toplam tutar -> 10 TL/kg
            await _inventoryManager.AddStockAsync(
                ingredient.Id, quantity: 10, unitCode: "box", type: StockTransactionType.Purchase,
                unitCost: 250m);

            var reloaded = await _ingredientRepository.GetAsync(ingredient.Id);
            reloaded.CurrentStock.ShouldBe(250m); // 10 koli * 25 kg
            reloaded.UnitCost.ShouldBe(10m); // 250 TL/koli DEĞİL
        });
    }

    /// <summary>
    /// REST-159: negatif başlangıç stoğunda ağırlıklı ortalama formülü anlamsız bir maliyet
    /// üretebileceğinden (hatta negatif çıkabilir), bu durumda ortalama ALINMAZ - doğrudan yeni
    /// alış fiyatı maliyet kabul edilir.
    /// </summary>
    [Fact]
    public async Task Should_Use_New_Purchase_Price_Directly_When_Starting_Stock_Is_Negative()
    {
        try
        {
            await WithUnitOfWorkAsync(async () =>
            {
                await _settingManager.SetForCurrentTenantAsync(InventorySettings.AllowNegativeStock, "true");

                var ingredient = await CreateTestIngredientAsync(initialStock: 0, unitCost: 10m);

                // Stoğu negatife çek (ör. AllowNegativeStock açıkken yapılmış bir satış) - kabul
                // sonrası da (-15) hâlâ negatif kalacağından AllowNegativeStock açık kalmalı.
                ingredient.AdjustStock(-20m, "negative start for test", allowNegative: true);
                await _ingredientRepository.UpdateAsync(ingredient, autoSave: true);

                await _inventoryManager.AddStockAsync(
                    ingredient.Id,
                    quantity: 5,
                    unitCode: "kg",
                    type: StockTransactionType.Purchase,
                    unitCost: 50m);

                var reloaded = await _ingredientRepository.GetAsync(ingredient.Id);
                reloaded.CurrentStock.ShouldBe(-15m); // -20 + 5
                reloaded.UnitCost.ShouldBe(50m); // ağırlıklı ortalama DEĞİL, doğrudan yeni fiyat
            });
        }
        finally
        {
            await WithUnitOfWorkAsync(async () =>
            {
                await _settingManager.SetForCurrentTenantAsync(InventorySettings.AllowNegativeStock, "false");
            });
        }
    }

    /// <summary>
    /// Negatif başlangıç stoğu, eklenen miktarla tam sıfırlandığında (CurrentStock == 0) eski
    /// (hatalı) ağırlıklı ortalama formülü sıfıra bölme hatası fırlatırdı - negatif-stok dalı bu
    /// senaryoyu da (division'a hiç girmeyerek) güvenli hale getiriyor.
    /// </summary>
    [Fact]
    public async Task Should_Not_Throw_DivideByZero_When_Negative_Stock_Is_Exactly_Zeroed_Out()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var ingredient = await CreateTestIngredientAsync(initialStock: 0, unitCost: 10m);

            ingredient.AdjustStock(-5m, "negative start for test", allowNegative: true);
            await _ingredientRepository.UpdateAsync(ingredient, autoSave: true);

            await _inventoryManager.AddStockAsync(
                ingredient.Id,
                quantity: 5,
                unitCode: "kg",
                type: StockTransactionType.Purchase,
                unitCost: 30m);

            var reloaded = await _ingredientRepository.GetAsync(ingredient.Id);
            reloaded.CurrentStock.ShouldBe(0m);
            reloaded.UnitCost.ShouldBe(30m);
        });
    }

    #region Tüketim hızı hesaplama (REST-161)

    [Fact]
    public async Task Should_Calculate_Daily_Consumption_Rate_From_Sale_And_Waste_Only()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var ingredient = await CreateTestIngredientAsync(initialStock: 1000, unitCost: 10m);

            await SeedTransactionAsync(ingredient, -100, StockTransactionType.Sale, daysAgo: 10);
            await SeedTransactionAsync(ingredient, -50, StockTransactionType.Waste, daysAgo: 5);
            // Purchase ve Adjustment tüketim SAYILMAMALI (bkz. REST-161 - açık beyaz liste)
            await SeedTransactionAsync(ingredient, 500, StockTransactionType.Purchase, daysAgo: 3);
            await SeedTransactionAsync(ingredient, -20, StockTransactionType.Adjustment, daysAgo: 2);

            var rates = await _inventoryManager.GetDailyConsumptionRatesAsync(new[] { ingredient.Id }, lookbackDays: 30);

            // (100 + 50) / 30 gün = 5
            rates[ingredient.Id].ShouldBe(5m);
        });
    }

    [Fact]
    public async Task Should_Ignore_Transactions_Outside_Lookback_Window()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var ingredient = await CreateTestIngredientAsync(initialStock: 1000, unitCost: 10m);

            await SeedTransactionAsync(ingredient, -100, StockTransactionType.Sale, daysAgo: 10);
            await SeedTransactionAsync(ingredient, -900, StockTransactionType.Sale, daysAgo: 40); // pencere dışı

            var rates = await _inventoryManager.GetDailyConsumptionRatesAsync(new[] { ingredient.Id }, lookbackDays: 30);

            rates[ingredient.Id].ShouldBe(100m / 30);
        });
    }

    [Fact]
    public async Task Should_Return_Zero_Consumption_For_Ingredient_With_No_Transactions()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var ingredient = await CreateTestIngredientAsync(initialStock: 100, unitCost: 10m);

            var rates = await _inventoryManager.GetDailyConsumptionRatesAsync(new[] { ingredient.Id }, lookbackDays: 30);

            rates[ingredient.Id].ShouldBe(0m);
        });
    }

    /// <summary>
    /// KRİTİK REGRESYON (bkz. REST-161 açıklaması): Zayi yeniden sınıflandırması (REST-137)
    /// append-only ters kayıt çifti oluşturur - aynı 250 birimlik tüketim için üç hareket:
    /// Sale -250 (orijinal), Sale +250 (ters kayıt), Waste -250 (yeniden sınıflandırma). Mutlak
    /// değer toplansaydı 750 çıkardı (gerçeğin 3 katı); işaretli toplam doğru sonucu (250) verir.
    /// </summary>
    [Fact]
    public async Task Should_Not_Triple_Count_Consumption_When_Waste_Reclassification_Reversal_Pair_Exists()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var ingredient = await CreateTestIngredientAsync(initialStock: 1000, unitCost: 10m);

            await SeedTransactionAsync(ingredient, -250, StockTransactionType.Sale, daysAgo: 5);
            await SeedTransactionAsync(ingredient, 250, StockTransactionType.Sale, daysAgo: 5);
            await SeedTransactionAsync(ingredient, -250, StockTransactionType.Waste, daysAgo: 5);

            var rates = await _inventoryManager.GetDailyConsumptionRatesAsync(new[] { ingredient.Id }, lookbackDays: 30);

            // (250 - 250 + 250) / 30 = 250 / 30, KESİNLİKLE 750/30 değil
            rates[ingredient.Id].ShouldBe(250m / 30);
        });
    }

    #endregion

    #region Eşzamanlılık koruması (REST-76)

    /// <summary>
    /// Ingredient (her ABP AggregateRoot gibi) bir ConcurrencyStamp taşıyor ve EF Core bunu
    /// UPDATE'in WHERE koşuluna otomatik ekliyor. Test host'u tek bağlantılı SQLite kullandığından
    /// ve transaction'lar kapalı olduğundan (bkz. InventoryTestsModule) gerçek iki thread'i
    /// yarıştırmak mümkün değil; bunun yerine "başka bir işlem araya girip satırı değiştirdi"
    /// senaryosu, izlenen entity'nin ConcurrencyStamp'ının orijinal (izlenen) değerini elle
    /// güncel-olmayan bir değere ayarlayarak deterministik biçimde simüle ediliyor.
    /// </summary>
    [Fact]
    public async Task Should_Throw_AbpDbConcurrencyException_When_ConcurrencyStamp_Is_Stale()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var ingredient = await CreateTestIngredientAsync(initialStock: 100, unitCost: 10m);
            var dbContext = await GetDbContextAsync();

            // CreateTestIngredientAsync'in autoSave:true'su gerçekten kaydediyor olsa da, entry'nin
            // durumunu (Unchanged + gerçek ConcurrencyStamp) burada AÇIKÇA doğrulayıp taze bir
            // başlangıç noktası sağlıyoruz - aşağıdaki bayatlatma tekniğinin bir INSERT'e değil
            // gerçek bir UPDATE'e karşı çalıştığından emin olmak için.
            await _unitOfWorkManager.Current!.SaveChangesAsync();
            dbContext.Entry(ingredient).State.ShouldBe(EntityState.Unchanged);

            // SavingChanges, SaveChanges'in SQL üretmeden HEMEN ÖNCE tetiklendiği için, entry'yi
            // burada bayatlatmak "başka bir işlem araya girip satırı az önce değiştirdi" senaryosunu
            // deterministik biçimde simüle ediyor (bkz. sınıf üstü açıklama).
            void StaleOnce(object? sender, SavingChangesEventArgs args)
            {
                dbContext.SavingChanges -= StaleOnce;
                dbContext.Entry(ingredient).OriginalValues["ConcurrencyStamp"] = Guid.NewGuid().ToString();
            }

            dbContext.SavingChanges += StaleOnce;

            ingredient.AdjustStock(-10, "concurrent write simulation");

            await Should.ThrowAsync<AbpDbConcurrencyException>(async () =>
                await _unitOfWorkManager.Current!.SaveChangesAsync());

            // Başarısız bir SaveChanges, entity'yi "Modified" durumunda ve bozuk OriginalValues'la
            // bırakır - temizlemezsek bu bloğu saran WithUnitOfWorkAsync'in kendi son
            // CompleteAsync()'i de AYNI çakışmaya çarpıp testi (yanlış noktadan) patlatır.
            await dbContext.Entry(ingredient).ReloadAsync();
        });
    }

    /// <summary>
    /// InventoryManager.ConsumeStockAsync/AddStockAsync, AbpDbConcurrencyException yakalayıp
    /// çakışan entry'leri veritabanındaki güncel değerlerle yeniden yükleyip (ReloadAsync) iş
    /// mantığını en baştan tekrar çalıştırıyor (bkz. ReloadConflictingEntriesAsync). Burada TEK
    /// SEFERLİK bir bayatlatma kancasıyla sadece İLK deneme çakıştırılıyor; retry'ın hem başarıyla
    /// tamamlandığını hem de ağırlıklı ortalama maliyetin çakışma sonrası tutarlı kaldığını doğruluyor.
    /// </summary>
    [Fact]
    public async Task AddStockAsync_Should_Retry_And_Keep_Weighted_Average_Cost_Consistent_After_Concurrency_Conflict()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var ingredient = await CreateTestIngredientAsync(initialStock: 100, unitCost: 10m);
            var dbContext = await GetDbContextAsync();

            void StaleOnce(object? sender, SavingChangesEventArgs args)
            {
                dbContext.SavingChanges -= StaleOnce;
                var entry = dbContext.Entry(ingredient);
                if (entry.State == EntityState.Modified)
                {
                    entry.OriginalValues["ConcurrencyStamp"] = Guid.NewGuid().ToString();
                }
            }

            dbContext.SavingChanges += StaleOnce;

            // İlk deneme AbpDbConcurrencyException'a çarpacak, InventoryManager entry'yi taze
            // veriyle yeniden yükleyip (CurrentStock=100, UnitCost=10, taze ConcurrencyStamp) ikinci
            // denemede baştan başlayacak (kanca zaten kendini abone iptal etti) - bu yüzden sonuç,
            // hiç çakışma olmamış gibi doğru olmalı.
            await _inventoryManager.AddStockAsync(
                ingredient.Id,
                quantity: 50,
                unitCode: "kg",
                type: StockTransactionType.Purchase,
                unitCost: 20m);

            var reloaded = await _ingredientRepository.GetAsync(ingredient.Id);
            reloaded.CurrentStock.ShouldBe(150m);
            Math.Round(reloaded.UnitCost, 2).ShouldBe(13.33m);
        });
    }

    /// <summary>
    /// Retry sınırı (3 deneme) tükendiğinde çıplak DbUpdateConcurrencyException yerine temiz bir
    /// BusinessException(StockConcurrencyConflict) fırlatılmalı. Her denemede entry'yi tekrar
    /// bayatlatarak (ReloadAsync sonrası bile çakışmanın SÜREKLİ devam ettiği bir durum) tüm
    /// denemelerin tükenmesi zorlanıyor.
    /// </summary>
    [Fact]
    public async Task ConsumeStockAsync_Should_Throw_BusinessException_When_Retries_Exhausted()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var ingredient = await CreateTestIngredientAsync(initialStock: 100, unitCost: 10m);

            var dbContext = await GetDbContextAsync();

            // Her SaveChanges denemesinden HEMEN ÖNCE entry'yi tekrar bayatlatan bir kanca:
            // SavingChanges event'i, ReloadAsync'in entry'yi "temizlemesinden" SONRA ama bir sonraki
            // SaveChanges'ten ÖNCE tekrar devreye girip çakışmanın kalıcı olmasını sağlıyor.
            void KeepStale(object? sender, SavingChangesEventArgs args)
            {
                var trackedEntry = dbContext.ChangeTracker.Entries<Ingredient>()
                    .FirstOrDefault(e => e.Entity.Id == ingredient.Id);
                if (trackedEntry != null && trackedEntry.State == EntityState.Modified)
                {
                    trackedEntry.OriginalValues["ConcurrencyStamp"] = Guid.NewGuid().ToString();
                }
            }

            dbContext.SavingChanges += KeepStale;
            try
            {
                var exception = await Record.ExceptionAsync(async () =>
                {
                    await _inventoryManager.ConsumeStockAsync(
                        ingredient.Id, quantity: 10, unitCode: "kg", type: StockTransactionType.Sale);
                });

                exception.ShouldNotBeNull();
                exception.ShouldBeOfType<BusinessException>();
                ((BusinessException)exception).Code.ShouldBe(InventoryErrorCodes.StockConcurrencyConflict);
            }
            finally
            {
                dbContext.SavingChanges -= KeepStale;

                // Son (tükenmiş) deneme de "Modified" + bozuk OriginalValues durumunda kalmış olur -
                // temizlemezsek bu bloğu saran WithUnitOfWorkAsync'in kendi son CompleteAsync()'i de
                // AYNI çakışmaya çarpıp testi (yanlış noktadan) patlatır.
                var trackedEntry = dbContext.ChangeTracker.Entries<Ingredient>()
                    .FirstOrDefault(e => e.Entity.Id == ingredient.Id);
                if (trackedEntry != null && trackedEntry.State == EntityState.Modified)
                {
                    await trackedEntry.ReloadAsync();
                }
            }
        });
    }

    #endregion

    #region GetOrCreateIngredientAsync (Madde 4)

    [Fact]
    public async Task Should_Create_Zero_Stock_Ingredient_When_Definition_Not_Yet_Stocked_In_Branch()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var organizationUnitId = Guid.NewGuid();
            _currentOu.Change(organizationUnitId);

            var definition = await CreateTestDefinitionAsync();

            var ingredient = await _inventoryManager.GetOrCreateIngredientAsync(definition.Id);

            ingredient.IngredientDefinitionId.ShouldBe(definition.Id);
            ingredient.OrganizationUnitId.ShouldBe(organizationUnitId);
            ingredient.CurrentStock.ShouldBe(0m);
        });
    }

    [Fact]
    public async Task Should_Reuse_Existing_Ingredient_When_Already_Stocked_In_Branch()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var organizationUnitId = Guid.NewGuid();
            _currentOu.Change(organizationUnitId);

            var existing = await CreateTestIngredientAsync(initialStock: 42, unitCost: 5m, organizationUnitId: organizationUnitId);

            var resolved = await _inventoryManager.GetOrCreateIngredientAsync(existing.IngredientDefinitionId);

            resolved.Id.ShouldBe(existing.Id);
            resolved.CurrentStock.ShouldBe(42m);
        });
    }

    [Fact]
    public async Task Should_Throw_When_No_Current_OrganizationUnit_Selected()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            _currentOu.Change(null);
            var definition = await CreateTestDefinitionAsync();

            var exception = await Assert.ThrowsAsync<BusinessException>(async () =>
            {
                await _inventoryManager.GetOrCreateIngredientAsync(definition.Id);
            });

            exception.Code.ShouldBe("Shared:OrganizationUnit:CurrentNotSelected");
        });
    }

    [Fact]
    public async Task Should_Throw_When_IngredientDefinition_Does_Not_Exist()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            _currentOu.Change(Guid.NewGuid());

            var exception = await Assert.ThrowsAsync<BusinessException>(async () =>
            {
                await _inventoryManager.GetOrCreateIngredientAsync(Guid.NewGuid());
            });

            exception.Code.ShouldBe("Inventory:IngredientDefinitionNotFound");
        });
    }

    /// <summary>
    /// Auto-oluşturma tüm işlem tiplerinde çalışır, ama sıfır stoklu bir kayıttan tüketim
    /// (Sale/Waste) doğal olarak InsufficientStock ile reddedilir - stoklanmamış bir malzemeden
    /// satış/fire yapılamaz. Şubede stok açmak için önce Purchase/Return/pozitif Adjustment gerekir.
    /// </summary>
    [Fact]
    public async Task Should_Reject_Consumption_From_Auto_Created_Zero_Stock_Ingredient()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            _currentOu.Change(Guid.NewGuid());
            var definition = await CreateTestDefinitionAsync();

            var ingredient = await _inventoryManager.GetOrCreateIngredientAsync(definition.Id);

            var exception = await Assert.ThrowsAsync<BusinessException>(async () =>
            {
                await _inventoryManager.ConsumeStockAsync(
                    ingredient.Id, quantity: 5, unitCode: "kg", type: StockTransactionType.Sale);
            });

            exception.Code.ShouldBe("Inventory:InsufficientStock");
        });
    }

    #endregion

    #region Şube dondurulduğunda stok engeli (REST-209)

    [Fact]
    public async Task AddStockAsync_Should_Throw_When_Branch_Is_Frozen()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var organizationUnitId = Guid.NewGuid();
            var ingredient = await CreateTestIngredientAsync(initialStock: 10, unitCost: 5m, organizationUnitId: organizationUnitId);

            await _branchOperationStateManager.FreezeAsync(organizationUnitId, BranchFreezeReason.StockCount, referenceId: null, Guid.NewGuid());

            var exception = await Assert.ThrowsAsync<BusinessException>(async () =>
            {
                await _inventoryManager.AddStockAsync(ingredient.Id, quantity: 5, unitCode: "kg", type: StockTransactionType.Purchase);
            });

            exception.Code.ShouldBe("Shared:BranchOperation:StockFrozen");
        });
    }

    [Fact]
    public async Task ConsumeStockAsync_Should_Throw_When_Branch_Is_Frozen()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var organizationUnitId = Guid.NewGuid();
            var ingredient = await CreateTestIngredientAsync(initialStock: 10, unitCost: 5m, organizationUnitId: organizationUnitId);

            await _branchOperationStateManager.FreezeAsync(organizationUnitId, BranchFreezeReason.StockCount, referenceId: null, Guid.NewGuid());

            var exception = await Assert.ThrowsAsync<BusinessException>(async () =>
            {
                await _inventoryManager.ConsumeStockAsync(ingredient.Id, quantity: 5, unitCode: "kg", type: StockTransactionType.Sale);
            });

            exception.Code.ShouldBe("Shared:BranchOperation:StockFrozen");
        });
    }

    /// <summary>
    /// bkz. REST-209 - istisna StockTransactionType.Adjustment'a göre DEĞİL, açık
    /// overrideBranchFreeze parametresine göre çalışır; bu yüzden Purchase/Sale gibi ADJUSTMENT
    /// OLMAYAN tiplerle de override:true verildiğinde geçmeli (StockCountAppService.ApproveAsync
    /// zaten Adjustment ile çağırıyor ama guard'ın kendisi type'tan tamamen bağımsız).
    /// </summary>
    [Fact]
    public async Task AddStockAsync_Should_Succeed_When_Frozen_But_OverrideBranchFreeze_Is_True()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var organizationUnitId = Guid.NewGuid();
            var ingredient = await CreateTestIngredientAsync(initialStock: 10, unitCost: 5m, organizationUnitId: organizationUnitId);

            await _branchOperationStateManager.FreezeAsync(organizationUnitId, BranchFreezeReason.StockCount, referenceId: null, Guid.NewGuid());

            await _inventoryManager.AddStockAsync(
                ingredient.Id, quantity: 5, unitCode: "kg", type: StockTransactionType.Adjustment, overrideBranchFreeze: true);

            var reloaded = await _ingredientRepository.GetAsync(ingredient.Id);
            reloaded.CurrentStock.ShouldBe(15m);
        });
    }

    [Fact]
    public async Task ConsumeStockAsync_Should_Succeed_When_Frozen_But_OverrideBranchFreeze_Is_True()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var organizationUnitId = Guid.NewGuid();
            var ingredient = await CreateTestIngredientAsync(initialStock: 10, unitCost: 5m, organizationUnitId: organizationUnitId);

            await _branchOperationStateManager.FreezeAsync(organizationUnitId, BranchFreezeReason.StockCount, referenceId: null, Guid.NewGuid());

            await _inventoryManager.ConsumeStockAsync(
                ingredient.Id, quantity: 4, unitCode: "kg", type: StockTransactionType.Adjustment, overrideBranchFreeze: true);

            var reloaded = await _ingredientRepository.GetAsync(ingredient.Id);
            reloaded.CurrentStock.ShouldBe(6m);
        });
    }

    [Fact]
    public async Task AddStockAsync_Should_Succeed_When_Branch_Is_Not_Frozen()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var ingredient = await CreateTestIngredientAsync(initialStock: 10, unitCost: 5m);

            await _inventoryManager.AddStockAsync(ingredient.Id, quantity: 5, unitCode: "kg", type: StockTransactionType.Purchase);

            var reloaded = await _ingredientRepository.GetAsync(ingredient.Id);
            reloaded.CurrentStock.ShouldBe(15m);
        });
    }

    #endregion

    #region Helpers

    private async Task<IngredientDefinition> CreateTestDefinitionAsync()
    {
        var baseUnit = new UnitOfMeasure("kg", "Kilogram", UnitType.Weight);
        var definition = new IngredientDefinition(
            Guid.NewGuid(),
            $"Ingredient-{Guid.NewGuid():N}",
            $"ING-{Guid.NewGuid():N}".Substring(0, 15),
            baseUnit);
        return await _definitionRepository.InsertAsync(definition, autoSave: true);
    }

    private async Task<Ingredient> CreateTestIngredientAsync(
        decimal initialStock,
        decimal unitCost,
        decimal reorderPoint = 0,
        Guid? organizationUnitId = null)
    {
        var baseUnit = new UnitOfMeasure("kg", "Kilogram", UnitType.Weight);
        var definition = new IngredientDefinition(
            Guid.NewGuid(),
            $"Ingredient-{Guid.NewGuid():N}",
            $"ING-{Guid.NewGuid():N}".Substring(0, 15),
            baseUnit);
        await _definitionRepository.InsertAsync(definition, autoSave: true);

        var ingredient = new Ingredient(Guid.NewGuid(), definition.Id, unitCost, "TRY");
        ingredient.SetReorderPoint(reorderPoint);

        if (organizationUnitId.HasValue)
        {
            ingredient.OrganizationUnitId = organizationUnitId.Value;
        }

        if (initialStock > 0)
        {
            ingredient.AdjustStock(initialStock, "Initial stock for test");
        }

        return await _ingredientRepository.InsertAsync(ingredient, autoSave: true);
    }

    #endregion
}
