using System;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using Restaurant.Inventory;
using Restaurant.Inventory.Entities;
using Restaurant.Inventory.Repositories;
using Restaurant.Inventory.Services;
using Shouldly;
using Volo.Abp;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Timing;
using Xunit;

namespace Restaurant.Inventory.Tests.DomainServices;

/// <summary>
/// Parti/lot takibi ve SKT. FEFO tüketim sırası, çoklu partiye bölünme, izlenmeyen
/// kova (parti bilgisi olmayan stok) ve otomatik zayi'ye dönüşüm (süresi geçen parti) davranışlarını
/// doğrular; ayrıca her senaryodan sonra SUM(StockBatch.Quantity) == Ingredient.CurrentStock
/// değişmezinin korunduğunu (tutarlılık testi - ticket'ın açıkça istediği).
/// </summary>
public class InventoryManager_StockBatch_Tests : InventoryIntegrationTestBase
{
    private readonly InventoryManager _inventoryManager;
    private readonly IRepository<Ingredient, Guid> _ingredientRepository;
    private readonly IRepository<IngredientDefinition, Guid> _definitionRepository;
    private readonly IStockBatchRepository _stockBatchRepository;
    private readonly IRepository<StockTransaction, Guid> _stockTransactionRepository;
    private readonly IClock _clock;

    public InventoryManager_StockBatch_Tests()
    {
        _inventoryManager = GetRequiredService<InventoryManager>();
        _ingredientRepository = GetRequiredService<IRepository<Ingredient, Guid>>();
        _definitionRepository = GetRequiredService<IRepository<IngredientDefinition, Guid>>();
        _stockBatchRepository = GetRequiredService<IStockBatchRepository>();
        _stockTransactionRepository = GetRequiredService<IRepository<StockTransaction, Guid>>();
        _clock = GetRequiredService<IClock>();
    }

    private async Task<Ingredient> CreateZeroStockIngredientAsync(decimal unitCost = 10m)
    {
        var baseUnit = new UnitOfMeasure("kg", "Kilogram", UnitType.Weight);
        var definition = new IngredientDefinition(
            Guid.NewGuid(), $"Ingredient-{Guid.NewGuid():N}", $"ING-{Guid.NewGuid():N}".Substring(0, 15), baseUnit);
        await _definitionRepository.InsertAsync(definition, autoSave: true);

        var ingredient = new Ingredient(Guid.NewGuid(), definition.Id, unitCost, "TRY");
        return await _ingredientRepository.InsertAsync(ingredient, autoSave: true);
    }

    /// <summary>Her testin sonunda çağrılır - ticket'ın istediği tutarlılık testi budur.</summary>
    private async Task AssertBatchesSumToCurrentStockAsync(Guid ingredientId)
    {
        var ingredient = await _ingredientRepository.GetAsync(ingredientId);
        var allBatches = await _stockBatchRepository.GetListAsync(b => b.IngredientId == ingredientId);

        allBatches.Sum(b => b.Quantity).ShouldBe(ingredient.CurrentStock);
    }

    #region Parti oluşturma / izlenmeyen kova (AddStockAsync)

    [Fact]
    public async Task AddStockAsync_Without_Batch_Info_Should_Use_Untracked_Bucket()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var ingredient = await CreateZeroStockIngredientAsync();

            var transaction = await _inventoryManager.AddStockAsync(
                ingredient.Id, quantity: 50, unitCode: "kg", type: StockTransactionType.Purchase);

            var batch = await _stockBatchRepository.GetAsync(transaction.BatchId!.Value);
            batch.IsUntracked.ShouldBeTrue();
            batch.Quantity.ShouldBe(50m);

            await AssertBatchesSumToCurrentStockAsync(ingredient.Id);
        });
    }

    [Fact]
    public async Task AddStockAsync_With_Batch_Info_Should_Create_Dated_Batch()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var ingredient = await CreateZeroStockIngredientAsync();
            var expiration = _clock.Now.Date.AddDays(10);

            var transaction = await _inventoryManager.AddStockAsync(
                ingredient.Id, quantity: 20, unitCode: "kg", type: StockTransactionType.Purchase,
                batchNumber: "LOT-001", expirationDate: expiration);

            var batch = await _stockBatchRepository.GetAsync(transaction.BatchId!.Value);
            batch.BatchNumber.ShouldBe("LOT-001");
            batch.ExpirationDate.ShouldBe(expiration);
            batch.Quantity.ShouldBe(20m);
            batch.IsUntracked.ShouldBeFalse();

            await AssertBatchesSumToCurrentStockAsync(ingredient.Id);
        });
    }

    [Fact]
    public async Task AddStockAsync_Should_Throw_When_ExpirationDate_Given_Without_BatchNumber()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var ingredient = await CreateZeroStockIngredientAsync();

            var exception = await Record.ExceptionAsync(() => _inventoryManager.AddStockAsync(
                ingredient.Id, quantity: 20, unitCode: "kg", type: StockTransactionType.Purchase,
                batchNumber: null, expirationDate: _clock.Now.Date.AddDays(5)));

            exception.ShouldNotBeNull();
            exception.ShouldBeOfType<BusinessException>();
            ((BusinessException)exception).Code.ShouldBe(InventoryErrorCodes.BatchNumberRequiredWhenExpirationDateSet);
        });
    }

    /// <summary>Aynı parti no + SKT'ye ikinci kez mal kabul edildiğinde YENİ satır AÇILMAZ, mevcut parti büyür.</summary>
    [Fact]
    public async Task AddStockAsync_Should_Merge_Into_Existing_Batch_With_Same_BatchNumber_And_ExpirationDate()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var ingredient = await CreateZeroStockIngredientAsync();
            var expiration = _clock.Now.Date.AddDays(10);

            var first = await _inventoryManager.AddStockAsync(
                ingredient.Id, quantity: 20, unitCode: "kg", type: StockTransactionType.Purchase,
                batchNumber: "LOT-001", expirationDate: expiration);

            var second = await _inventoryManager.AddStockAsync(
                ingredient.Id, quantity: 15, unitCode: "kg", type: StockTransactionType.Purchase,
                batchNumber: "LOT-001", expirationDate: expiration);

            second.BatchId.ShouldBe(first.BatchId);

            var batch = await _stockBatchRepository.GetAsync(first.BatchId!.Value);
            batch.Quantity.ShouldBe(35m);

            var allBatches = await _stockBatchRepository.GetListAsync(b => b.IngredientId == ingredient.Id);
            allBatches.Count.ShouldBe(1);

            await AssertBatchesSumToCurrentStockAsync(ingredient.Id);
        });
    }

    #endregion

    #region FEFO tüketim

    [Fact]
    public async Task ConsumeStockAsync_Should_Draw_From_Soonest_Expiring_Batch_First()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var ingredient = await CreateZeroStockIngredientAsync();

            var soon = await _inventoryManager.AddStockAsync(
                ingredient.Id, 10, "kg", StockTransactionType.Purchase,
                batchNumber: "LOT-SOON", expirationDate: _clock.Now.Date.AddDays(3));
            await _inventoryManager.AddStockAsync(
                ingredient.Id, 10, "kg", StockTransactionType.Purchase,
                batchNumber: "LOT-LATER", expirationDate: _clock.Now.Date.AddDays(30));

            var transactions = await _inventoryManager.ConsumeStockAsync(
                ingredient.Id, quantity: 4, unitCode: "kg", type: StockTransactionType.Sale);

            transactions.Count.ShouldBe(1);
            transactions[0].BatchId.ShouldBe(soon.BatchId);

            var soonBatch = await _stockBatchRepository.GetAsync(soon.BatchId!.Value);
            soonBatch.Quantity.ShouldBe(6m); // 10 - 4, henüz tükenmedi

            await AssertBatchesSumToCurrentStockAsync(ingredient.Id);
        });
    }

    [Fact]
    public async Task ConsumeStockAsync_Should_Split_Across_Multiple_Batches_When_First_Is_Insufficient()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var ingredient = await CreateZeroStockIngredientAsync();

            var soon = await _inventoryManager.AddStockAsync(
                ingredient.Id, 5, "kg", StockTransactionType.Purchase,
                batchNumber: "LOT-SOON", expirationDate: _clock.Now.Date.AddDays(3));
            var later = await _inventoryManager.AddStockAsync(
                ingredient.Id, 20, "kg", StockTransactionType.Purchase,
                batchNumber: "LOT-LATER", expirationDate: _clock.Now.Date.AddDays(30));

            // 5 kg ilk partide var, 3 kg daha ikinci partiden gerekiyor (toplam 8 kg).
            var transactions = await _inventoryManager.ConsumeStockAsync(
                ingredient.Id, quantity: 8, unitCode: "kg", type: StockTransactionType.Sale);

            transactions.Count.ShouldBe(2);
            transactions.ShouldContain(t => t.BatchId == soon.BatchId && t.Quantity == -5m);
            transactions.ShouldContain(t => t.BatchId == later.BatchId && t.Quantity == -3m);

            var soonBatch = await _stockBatchRepository.GetAsync(soon.BatchId!.Value);
            soonBatch.Quantity.ShouldBe(0m);
            var laterBatch = await _stockBatchRepository.GetAsync(later.BatchId!.Value);
            laterBatch.Quantity.ShouldBe(17m); // 20 - 3

            await AssertBatchesSumToCurrentStockAsync(ingredient.Id);
        });
    }

    [Fact]
    public async Task ConsumeStockAsync_Should_Draw_From_Untracked_Bucket_Last()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var ingredient = await CreateZeroStockIngredientAsync();

            // Parti bilgisiz stok (izlenmeyen kova) - kronolojik olarak ÖNCE eklendi.
            await _inventoryManager.AddStockAsync(
                ingredient.Id, 100, "kg", StockTransactionType.Purchase);

            // Dated bir parti SONRA eklendi - FEFO'da SKT'si olan her zaman izlenmeyen kovadan önce gelir.
            var dated = await _inventoryManager.AddStockAsync(
                ingredient.Id, 10, "kg", StockTransactionType.Purchase,
                batchNumber: "LOT-001", expirationDate: _clock.Now.Date.AddDays(5));

            var transactions = await _inventoryManager.ConsumeStockAsync(
                ingredient.Id, quantity: 6, unitCode: "kg", type: StockTransactionType.Sale);

            transactions.Count.ShouldBe(1);
            transactions[0].BatchId.ShouldBe(dated.BatchId);

            await AssertBatchesSumToCurrentStockAsync(ingredient.Id);
        });
    }

    #endregion

    #region Otomatik zayi (SKT geçen parti) - REST-176 KARAR 2

    /// <summary>
    /// KARAR 2'nin çekirdek testi: SKT geçen parti satışı ENGELLEMEZ - FEFO seçiminden otomatik
    /// çıkar (bu ingredient'e dokunulduğu anda Zayi'ye dönüşür), geçerli partiden düşüm devam eder.
    /// </summary>
    [Fact]
    public async Task ConsumeStockAsync_Should_Automatically_Waste_Expired_Batch_And_Exclude_It_From_Fefo()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var ingredient = await CreateZeroStockIngredientAsync();

            var expired = await _inventoryManager.AddStockAsync(
                ingredient.Id, 10, "kg", StockTransactionType.Purchase,
                batchNumber: "LOT-EXPIRED", expirationDate: _clock.Now.Date.AddDays(-1));
            var valid = await _inventoryManager.AddStockAsync(
                ingredient.Id, 10, "kg", StockTransactionType.Purchase,
                batchNumber: "LOT-VALID", expirationDate: _clock.Now.Date.AddDays(10));

            var transactions = await _inventoryManager.ConsumeStockAsync(
                ingredient.Id, quantity: 4, unitCode: "kg", type: StockTransactionType.Sale);

            // Satış GEÇERLİ partiden karşılanmalı - süresi geçmiş parti FEFO'ya hiç girmemeli.
            transactions.Count.ShouldBe(1);
            transactions[0].BatchId.ShouldBe(valid.BatchId);
            transactions[0].Type.ShouldBe(StockTransactionType.Sale);

            var expiredBatch = await _stockBatchRepository.GetAsync(expired.BatchId!.Value);
            expiredBatch.Quantity.ShouldBe(0m); // otomatik zayi ile sıfırlandı

            var autoWaste = (await _stockTransactionRepository.GetListAsync(
                t => t.BatchId == expired.BatchId && t.Type == StockTransactionType.Waste)).Single();
            autoWaste.Quantity.ShouldBe(-10m);

            await AssertBatchesSumToCurrentStockAsync(ingredient.Id);
        });
    }

    [Fact]
    public async Task ConsumeStockAsync_Should_Not_Touch_Batches_That_Have_Not_Expired_Yet()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var ingredient = await CreateZeroStockIngredientAsync();

            var notYetExpired = await _inventoryManager.AddStockAsync(
                ingredient.Id, 10, "kg", StockTransactionType.Purchase,
                batchNumber: "LOT-001", expirationDate: _clock.Now.Date); // bugün - henüz geçmedi

            await _inventoryManager.ConsumeStockAsync(
                ingredient.Id, quantity: 1, unitCode: "kg", type: StockTransactionType.Sale);

            var wasteTransactions = await _stockTransactionRepository.GetListAsync(
                t => t.BatchId == notYetExpired.BatchId && t.Type == StockTransactionType.Waste);
            wasteTransactions.ShouldBeEmpty();

            await AssertBatchesSumToCurrentStockAsync(ingredient.Id);
        });
    }

    #endregion

    #region Sayım/Düzeltme uyumu - "parti bazında değil malzeme bazında"

    [Fact]
    public async Task Adjustment_Without_Batch_Info_Should_Affect_Untracked_Bucket_Only()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var ingredient = await CreateZeroStockIngredientAsync();

            var dated = await _inventoryManager.AddStockAsync(
                ingredient.Id, 10, "kg", StockTransactionType.Purchase,
                batchNumber: "LOT-001", expirationDate: _clock.Now.Date.AddDays(10));

            // Sayım fazlası - parti belirtilmeden, StockCountAppService'in yaptığı gibi.
            await _inventoryManager.AddStockAsync(
                ingredient.Id, 3, "kg", StockTransactionType.Adjustment);

            var datedBatch = await _stockBatchRepository.GetAsync(dated.BatchId!.Value);
            datedBatch.Quantity.ShouldBe(10m); // dokunulmadı

            var untracked = (await _stockBatchRepository.GetListAsync(
                b => b.IngredientId == ingredient.Id && b.BatchNumber == null)).Single();
            untracked.Quantity.ShouldBe(3m);

            await AssertBatchesSumToCurrentStockAsync(ingredient.Id);
        });
    }

    #endregion

    #region Parti kimliği

    /// <summary>Parti kutuda ve bulutta ayrı oluşur; iki taraf aynı partiye aynı kimliği vermeli.</summary>
    [Fact]
    public async Task Should_Create_Batch_With_Id_Derived_From_Card_Number_And_Expiration_Day()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var ingredient = await CreateZeroStockIngredientAsync();
            var expiration = _clock.Now.Date.AddDays(10);

            var dated = await _inventoryManager.AddStockAsync(
                ingredient.Id, quantity: 20, unitCode: "kg", type: StockTransactionType.Purchase,
                batchNumber: "LOT-353", expirationDate: expiration);
            var untracked = await _inventoryManager.AddStockAsync(
                ingredient.Id, quantity: 5, unitCode: "kg", type: StockTransactionType.Purchase);

            dated.BatchId.ShouldBe(StockBatchId.Create(ingredient.Id, "LOT-353", expiration));
            untracked.BatchId.ShouldBe(StockBatchId.Create(ingredient.Id, null, null));
        });
    }

    [Fact]
    public void Should_Give_Same_Batch_Id_When_Expiration_Differs_Only_In_Time_Or_Kind()
    {
        var ingredientId = Guid.NewGuid();
        var day = new DateTime(2026, 10, 20);

        StockBatchId.Create(ingredientId, "LOT", DateTime.SpecifyKind(day, DateTimeKind.Utc))
            .ShouldBe(StockBatchId.Create(ingredientId, "LOT", day.AddHours(13)));
        StockBatchId.Create(ingredientId, "LOT", day).ShouldNotBe(StockBatchId.Create(ingredientId, "LOT", day.AddDays(1)));
        StockBatchId.Create(ingredientId, "LOT", day).ShouldNotBe(StockBatchId.Create(ingredientId, "LOT-2", day));
        StockBatchId.Create(ingredientId, null, null).ShouldNotBe(StockBatchId.Create(Guid.NewGuid(), null, null));
    }

    [Fact]
    public void Should_Give_Same_Batch_Id_When_Thread_Culture_Uses_Another_Calendar()
    {
        var ingredientId = Guid.NewGuid();
        var day = new DateTime(2026, 10, 20);
        var expected = StockBatchId.Create(ingredientId, "LOT", day);
        var previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("th-TH");

            StockBatchId.Create(ingredientId, "LOT", day).ShouldBe(expected);
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    [Fact]
    public async Task Should_Reuse_Batch_When_Expiration_Of_Same_Day_Arrives_With_Another_Time()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var ingredient = await CreateZeroStockIngredientAsync();
            var day = _clock.Now.Date.AddDays(10);

            var first = await _inventoryManager.AddStockAsync(
                ingredient.Id, quantity: 20, unitCode: "kg", type: StockTransactionType.Purchase,
                batchNumber: "LOT-353", expirationDate: day);
            var second = await _inventoryManager.AddStockAsync(
                ingredient.Id, quantity: 5, unitCode: "kg", type: StockTransactionType.Purchase,
                batchNumber: "LOT-353", expirationDate: day.AddHours(9));

            second.BatchId.ShouldBe(first.BatchId);
            (await _stockBatchRepository.GetAsync(first.BatchId!.Value)).Quantity.ShouldBe(25m);
            await AssertBatchesSumToCurrentStockAsync(ingredient.Id);
        });
    }

    #endregion
}
