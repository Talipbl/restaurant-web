using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Restaurant.Inventory.Dtos.StockTransactionDtos;
using Restaurant.Inventory.Entities;
using Restaurant.Inventory.Services;
using Restaurant.Shared.Data;
using Restaurant.Shared.Enums;
using Restaurant.Shared.Organizations;
using Shouldly;
using Volo.Abp;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Identity;
using Xunit;

namespace Restaurant.Inventory.Tests.ApplicationServices;

public class StockTransactionAppService_Tests : InventoryIntegrationTestBase
{
    private readonly IStockTransactionAppService _stockTransactionAppService;
    private readonly IRepository<IngredientDefinition, Guid> _definitionRepository;
    private readonly IRepository<OrganizationUnit, Guid> _organizationUnitRepository;
    private readonly ICurrentOrganizationUnit _currentOu;
    private readonly BranchOperationStateManager _branchOperationStateManager;

    private static int _nextOuCode = 6000;

    public StockTransactionAppService_Tests()
    {
        _stockTransactionAppService = GetRequiredService<IStockTransactionAppService>();
        _definitionRepository = GetRequiredService<IRepository<IngredientDefinition, Guid>>();
        _organizationUnitRepository = GetRequiredService<IRepository<OrganizationUnit, Guid>>();
        _currentOu = GetRequiredService<ICurrentOrganizationUnit>();
        _branchOperationStateManager = GetRequiredService<BranchOperationStateManager>();

        var ou = CreateOrganizationUnitInstance("Test Branch", (_nextOuCode++).ToString());
        _organizationUnitRepository.InsertAsync(ou, autoSave: true).GetAwaiter().GetResult();
        _currentOu.Change(ou.Id);
    }

    private static readonly System.Reflection.PropertyInfo CodePropertyInfo =
        typeof(OrganizationUnit).GetProperty(nameof(OrganizationUnit.Code))!;

    private static OrganizationUnit CreateOrganizationUnitInstance(string displayName, string code)
    {
        var ou = new OrganizationUnit(Guid.NewGuid(), displayName);
        CodePropertyInfo.SetValue(ou, code);
        return ou;
    }

    private async Task<IngredientDefinition> CreateDefinitionAsync(string name, string code)
    {
        var baseUnit = new UnitOfMeasure("kg", "Kilogram", UnitType.Weight);
        var definition = new IngredientDefinition(Guid.NewGuid(), name, code, baseUnit);
        return await _definitionRepository.InsertAsync(definition, autoSave: true);
    }

    /// <summary>
    /// REST-170 kabul kriteri: serbest tek yönlü bir Transfer fişi StockTransactionAppService
    /// üzerinden kesilemez - karşı taraf hareketsiz kalan bir çıkış/giriş oluşurdu. Transfer
    /// hareketleri yalnızca StockTransferAppService (bkz. REST-172) üzerinden, birbirine belge/
    /// transfer numarasıyla bağlı ÇİFT hareket olarak oluşur (bkz. StockTransferAppService_Tests).
    /// </summary>
    [Fact]
    public async Task Should_Reject_Free_Form_Transfer_Transaction()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var definition = await CreateDefinitionAsync("Un", "ING-ST-FLOUR");

            var exception = await Assert.ThrowsAsync<BusinessException>(async () =>
            {
                await _stockTransactionAppService.CreateAsync(new CreateStockTransactionDto
                {
                    IngredientDefinitionId = definition.Id,
                    Quantity = 10,
                    UnitCode = "kg",
                    Type = 6 // StockTransactionType.Transfer
                });
            });

            exception.Code.ShouldBe("Inventory:InvalidTransactionType");
        });
    }

    /// <summary>
    /// bkz. REST-209 - manuel stok girişi/çıkışı, şube "Sayımda" iken (admin dahil, izin bazlı
    /// bypass olmadan) reddedilir. Adjustment tipiyle de aynı sonuç: guard type'a göre değil, açık
    /// overrideBranchFreeze parametresine göre çalışır (bkz. InventoryManager) - manuel ekran bunu
    /// hiç geçmediğinden Adjustment seçilerek freeze bypass EDİLEMEZ.
    /// </summary>
    [Fact]
    public async Task Should_Reject_Manual_Adjustment_When_Branch_Is_Frozen()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var definition = await CreateDefinitionAsync("Şeker", "ING-ST-SUGAR-FROZEN");

            await _branchOperationStateManager.FreezeAsync(
                _currentOu.Id!.Value, BranchFreezeReason.StockCount, referenceId: null, Guid.NewGuid());

            var exception = await Assert.ThrowsAsync<BusinessException>(async () =>
            {
                await _stockTransactionAppService.CreateAsync(new CreateStockTransactionDto
                {
                    IngredientDefinitionId = definition.Id,
                    Quantity = 5,
                    UnitCode = "kg",
                    Type = 3 // StockTransactionType.Adjustment
                });
            });

            exception.Code.ShouldBe("Shared:BranchOperation:StockFrozen");
        });
    }

    /// <summary>
    /// bkz. REST-341 (spec 0003, CB-4b) - kutunun onayladığı fire replay'de, bulutun bakiyesi
    /// yetmese de kabul edilir; bakiye eksiye düşer. Eksi stok ayarı kapalı.
    /// </summary>
    [Fact]
    public async Task Should_Accept_Waste_With_Insufficient_Stock_During_Replay()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var definition = await CreateDefinitionAsync("Domates", "ING-ST-TOMATO-REPLAY");

            List<StockTransactionDto> result;
            using (ReplayScope())
            {
                result = await _stockTransactionAppService.CreateAsync(new CreateStockTransactionDto
                {
                    IngredientDefinitionId = definition.Id,
                    Quantity = 3,
                    UnitCode = "kg",
                    Type = (int)StockTransactionType.Waste
                });
            }

            var ingredient = await GetRequiredService<IRepository<Ingredient, Guid>>().GetAsync(result[0].IngredientId);
            ingredient.CurrentStock.ShouldBe(-3m);
        });
    }

    /// <summary>
    /// Replay yalnız "eksiye izin" kuralını atlar; şube dondurma gibi diğer kontroller yerinde kalır
    /// (docs/pitfalls.md "Guard'ı atlayan bayrak").
    /// </summary>
    [Fact]
    public async Task Should_Still_Reject_Waste_During_Replay_When_Branch_Is_Frozen()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var definition = await CreateDefinitionAsync("Biber", "ING-ST-PEPPER-REPLAY");
            await _branchOperationStateManager.FreezeAsync(
                _currentOu.Id!.Value, BranchFreezeReason.StockCount, referenceId: null, Guid.NewGuid());

            using (ReplayScope())
            {
                var exception = await Assert.ThrowsAsync<BusinessException>(() => _stockTransactionAppService.CreateAsync(
                    new CreateStockTransactionDto
                    {
                        IngredientDefinitionId = definition.Id,
                        Quantity = 3,
                        UnitCode = "kg",
                        Type = (int)StockTransactionType.Waste
                    }));

                exception.Code.ShouldBe("Shared:BranchOperation:StockFrozen");
            }
        });
    }

    private IDisposable ReplayScope() =>
        GetRequiredService<Restaurant.Shared.Sync.IReplayContext>().Change(new Restaurant.Shared.Sync.ReplayOperation(
            Guid.NewGuid(), Guid.NewGuid(), DateTime.Now, System.Text.Json.JsonSerializer.SerializeToElement(new { })));
}
