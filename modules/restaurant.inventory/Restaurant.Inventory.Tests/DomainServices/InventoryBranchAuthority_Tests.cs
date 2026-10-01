using Restaurant.Inventory.Entities;
using Restaurant.Inventory.Services;
using Restaurant.Shared;
using Restaurant.Shared.Data;
using Restaurant.Shared.Enums;
using Restaurant.Shared.Organizations;
using Shouldly;
using System;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.Domain.Repositories;
using Xunit;

namespace Restaurant.Inventory.Tests.DomainServices;

/// <summary>
/// bkz. REST-321 - envanterin şube yazma yollarında tek yazar garantisi.
///
/// <para>
/// Buradaki asıl bulgu <see cref="Override_Should_Skip_Only_The_Stock_Freeze"/>: REST-209'da
/// eklenen <c>overrideBranchFreeze</c> bayrağı tek başına ÜÇ kontrolü birden kapatıyordu (stok
/// dondurma, geçiş kilidi, şubenin sahipliği). Sayım onayı bu bayrakla çağrıldığı için, cutover
/// sırasında ya da aktif kutulu bir şubede stok hareketi yazabiliyordu — yani guard'sız bir
/// yazma yolu vardı ve yeşil testlerin arkasında duruyordu.
/// </para>
/// </summary>
public class InventoryBranchAuthority_Tests : InventoryIntegrationTestBase
{
    private readonly InventoryManager _inventoryManager;
    private readonly IRepository<Ingredient, Guid> _ingredientRepository;
    private readonly IRepository<IngredientDefinition, Guid> _definitionRepository;
    private readonly BranchOperationStateManager _branchOperationStateManager;

    public InventoryBranchAuthority_Tests()
    {
        _inventoryManager = GetRequiredService<InventoryManager>();
        _ingredientRepository = GetRequiredService<IRepository<Ingredient, Guid>>();
        _definitionRepository = GetRequiredService<IRepository<IngredientDefinition, Guid>>();
        _branchOperationStateManager = GetRequiredService<BranchOperationStateManager>();
    }

    [Fact]
    public async Task AddStock_Should_Be_Rejected_When_Authority_Is_Held_By_Box()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var ouId = Guid.NewGuid();
            var ingredient = await CreateIngredientAsync(ouId);

            await _branchOperationStateManager.AssignBranchAuthorityAsync(ouId, Guid.NewGuid());

            var exception = await Should.ThrowAsync<BusinessException>(() => _inventoryManager.AddStockAsync(
                ingredient.Id, quantity: 5, unitCode: "kg", type: StockTransactionType.Purchase));

            exception.Code.ShouldBe(SharedErrorCodes.BranchAuthorityHeldByBox);
        });
    }

    [Fact]
    public async Task ConsumeStock_Should_Be_Rejected_When_Authority_Is_Held_By_Box()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var ouId = Guid.NewGuid();
            var ingredient = await CreateIngredientAsync(ouId);

            await _branchOperationStateManager.AssignBranchAuthorityAsync(ouId, Guid.NewGuid());

            var exception = await Should.ThrowAsync<BusinessException>(() => _inventoryManager.ConsumeStockAsync(
                ingredient.Id, quantity: 5, unitCode: "kg", type: StockTransactionType.Sale));

            exception.Code.ShouldBe(SharedErrorCodes.BranchAuthorityHeldByBox);
        });
    }

    [Fact]
    public async Task ReturnStockToSupplier_Should_Be_Rejected_When_Branch_Is_Cutover_Locked()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var ouId = Guid.NewGuid();
            var ingredient = await CreateIngredientAsync(ouId);

            await _branchOperationStateManager.LockForCutoverAsync(ouId, Guid.NewGuid(), Guid.NewGuid());

            var exception = await Should.ThrowAsync<BusinessException>(
                () => _inventoryManager.ReturnStockToSupplierAsync(
                    ingredient.Id, quantity: 1, unitCode: "kg", unitCostAtReceipt: 5m));

            exception.Code.ShouldBe(SharedErrorCodes.BranchCutoverLocked);
        });
    }

    /// <summary>
    /// Bayrak stok dondurmayı atlar — bu davranış REST-209'dan beri doğru ve korunuyor — ama
    /// geçiş kilidini ve şubenin sahipliğini ATLAMAZ. Sayım onayı şubeyi kendisi dondurduğu için
    /// birinciye ihtiyaç duyar; ikincisine hakkı yoktur.
    /// </summary>
    [Fact]
    public async Task Override_Should_Skip_Only_The_Stock_Freeze()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var ouId = Guid.NewGuid();
            var ingredient = await CreateIngredientAsync(ouId);

            await _branchOperationStateManager.FreezeAsync(
                ouId, BranchFreezeReason.StockCount, referenceId: null, Guid.NewGuid());

            // Dondurma atlanır.
            await _inventoryManager.AddStockAsync(
                ingredient.Id, quantity: 5, unitCode: "kg",
                type: StockTransactionType.Adjustment, overrideBranchFreeze: true);

            // Geçiş kilidi atlanmaz.
            await _branchOperationStateManager.LockForCutoverAsync(ouId, Guid.NewGuid(), Guid.NewGuid());

            var exception = await Should.ThrowAsync<BusinessException>(() => _inventoryManager.AddStockAsync(
                ingredient.Id, quantity: 5, unitCode: "kg",
                type: StockTransactionType.Adjustment, overrideBranchFreeze: true));

            exception.Code.ShouldBe(SharedErrorCodes.BranchCutoverLocked);
        });
    }

    private async Task<Ingredient> CreateIngredientAsync(Guid organizationUnitId)
    {
        var definition = new IngredientDefinition(
            Guid.NewGuid(),
            $"Ingredient-{Guid.NewGuid():N}",
            $"ING-{Guid.NewGuid():N}"[..15],
            new UnitOfMeasure("kg", "Kilogram", UnitType.Weight));

        await _definitionRepository.InsertAsync(definition, autoSave: true);

        var ingredient = new Ingredient(Guid.NewGuid(), definition.Id, unitCost: 5m, "TRY")
        {
            OrganizationUnitId = organizationUnitId
        };

        ingredient.AdjustStock(50, "test");

        return await _ingredientRepository.InsertAsync(ingredient, autoSave: true);
    }
}
