using Microsoft.Extensions.DependencyInjection;
using System;
using System.Linq;
using System.Security.Claims;
using System.Threading.Tasks;
using Restaurant.Inventory.Dtos.StockTransferDtos;
using Restaurant.Inventory.Entities;
using Restaurant.Inventory.Repositories;
using Restaurant.Inventory.Services;
using Restaurant.Shared.Data;
using Restaurant.Shared.Enums;
using Restaurant.Shared.Organizations;
using Shouldly;
using Volo.Abp;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Identity;
using Volo.Abp.Security.Claims;
using Volo.Abp.Timing;
using Xunit;

namespace Restaurant.Inventory.Tests.ApplicationServices;

public class StockTransferAppService_Tests : InventoryIntegrationTestBase
{
    private readonly IStockTransferAppService _stockTransferAppService;
    private readonly IRepository<IngredientDefinition, Guid> _definitionRepository;
    private readonly IRepository<Ingredient, Guid> _ingredientRepository;
    private readonly IRepository<StockTransaction, Guid> _stockTransactionRepository;
    private readonly IRepository<OrganizationUnit, Guid> _organizationUnitRepository;
    private readonly IStockBatchRepository _stockBatchRepository;
    private readonly InventoryManager _inventoryManager;
    private readonly ICurrentOrganizationUnit _currentOu;
    private readonly ICurrentPrincipalAccessor _currentPrincipalAccessor;
    private readonly IClock _clock;

    private readonly OrganizationUnit _sourceOu;
    private readonly OrganizationUnit _destinationOu;

    private static int _nextOuCode = 5000;

    public StockTransferAppService_Tests()
    {
        _stockTransferAppService = GetRequiredService<IStockTransferAppService>();
        _definitionRepository = GetRequiredService<IRepository<IngredientDefinition, Guid>>();
        _ingredientRepository = GetRequiredService<IRepository<Ingredient, Guid>>();
        _stockTransactionRepository = GetRequiredService<IRepository<StockTransaction, Guid>>();
        _organizationUnitRepository = GetRequiredService<IRepository<OrganizationUnit, Guid>>();
        _stockBatchRepository = GetRequiredService<IStockBatchRepository>();
        _inventoryManager = GetRequiredService<InventoryManager>();
        _currentOu = GetRequiredService<ICurrentOrganizationUnit>();
        _currentPrincipalAccessor = GetRequiredService<ICurrentPrincipalAccessor>();
        _clock = GetRequiredService<IClock>();

        _sourceOu = CreateOrganizationUnitInstance("Kaynak Şube", (_nextOuCode++).ToString());
        _destinationOu = CreateOrganizationUnitInstance("Hedef Şube", (_nextOuCode++).ToString());
        _organizationUnitRepository.InsertAsync(_sourceOu, autoSave: true).GetAwaiter().GetResult();
        _organizationUnitRepository.InsertAsync(_destinationOu, autoSave: true).GetAwaiter().GetResult();

        // Transfer belgeleri kaynak şubede (o anki ambient OU) oluşturulur (bkz. StockTransferAppService.CreateAsync).
        _currentOu.Change(_sourceOu.Id);
    }

    private static readonly System.Reflection.PropertyInfo CodePropertyInfo =
        typeof(OrganizationUnit).GetProperty(nameof(OrganizationUnit.Code))!;

    private static OrganizationUnit CreateOrganizationUnitInstance(string displayName, string code)
    {
        var ou = new OrganizationUnit(Guid.NewGuid(), displayName);
        CodePropertyInfo.SetValue(ou, code);
        return ou;
    }

    #region Helpers

    private async Task<IngredientDefinition> CreateDefinitionAsync(string name, string code)
    {
        // Her tanım için TAZE bir UnitOfMeasure örneği - bkz. StockCountAppService_Tests'teki aynı gerekçe.
        var baseUnit = new UnitOfMeasure("kg", "Kilogram", UnitType.Weight);
        var definition = new IngredientDefinition(Guid.NewGuid(), name, code, baseUnit);
        return await _definitionRepository.InsertAsync(definition, autoSave: true);
    }

    private async Task<Ingredient> CreateIngredientAsync(IngredientDefinition definition, Guid organizationUnitId, decimal currentStock, decimal unitCost)
    {
        var ingredient = new Ingredient(Guid.NewGuid(), definition.Id, unitCost);
        ingredient.OrganizationUnitId = organizationUnitId;

        if (currentStock != 0)
        {
            ingredient.AdjustStock(currentStock, "seed", allowNegative: true);
        }

        return await _ingredientRepository.InsertAsync(ingredient, autoSave: true);
    }

    private IDisposable SetCurrentUser(Guid userId)
    {
        var identity = new ClaimsIdentity();
        identity.AddClaim(new Claim(AbpClaimTypes.UserId, userId.ToString()));
        return _currentPrincipalAccessor.Change(new ClaimsPrincipal(identity));
    }

    private Task<StockTransferDto> CreateTransferAsync(Guid ingredientDefinitionId, decimal sentQuantity, string unitCode = "kg")
    {
        return _stockTransferAppService.CreateAsync(new CreateStockTransferDto
        {
            DestinationOrganizationUnitId = _destinationOu.Id,
            Lines = new() { new CreateStockTransferLineDto { IngredientDefinitionId = ingredientDefinitionId, SentQuantity = sentQuantity, UnitCode = unitCode } }
        });
    }

    /// <summary>
    /// Ambient current OU'yu geçici olarak değiştirip action'ı çalıştırır, sonra ESKİ değere geri
    /// döner - Send yalnızca kaynak, Receive/Cancel yalnızca hedef şubenin ambient OU'suyla
    /// yapılabildiğinden (bkz. StockTransferAppService.EnsureCurrentBranchIs) testte iki şube
    /// arasında geçiş yapmak gerekiyor.
    /// </summary>
    private async Task<T> AsBranchAsync<T>(Guid organizationUnitId, Func<Task<T>> action)
    {
        var previous = _currentOu.Id;
        _currentOu.Change(organizationUnitId);
        try
        {
            return await action();
        }
        finally
        {
            _currentOu.Change(previous);
        }
    }

    private Task<StockTransferDto> SendAsUserAsync(Guid transferId)
    {
        return AsBranchAsync(_sourceOu.Id, async () =>
        {
            using (SetCurrentUser(Guid.NewGuid()))
            {
                return await _stockTransferAppService.SendAsync(transferId);
            }
        });
    }

    private Task<StockTransferDto> ReceiveAsUserAsync(Guid transferId, int lineId, decimal receivedQuantity)
    {
        return AsBranchAsync(_destinationOu.Id, async () =>
        {
            using (SetCurrentUser(Guid.NewGuid()))
            {
                return await _stockTransferAppService.ReceiveAsync(transferId, new ReceiveStockTransferDto
                {
                    Lines = new() { new ReceiveStockTransferLineDto { LineId = lineId, ReceivedQuantity = receivedQuantity } }
                });
            }
        });
    }

    private Task<StockTransferDto> CancelAsDestinationAsync(Guid transferId)
    {
        return AsBranchAsync(_destinationOu.Id, () => _stockTransferAppService.CancelAsync(transferId));
    }

    #endregion

    #region Oluşturma (REST-171)

    [Fact]
    public async Task Should_Throw_When_Source_Equals_Destination()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var definition = await CreateDefinitionAsync("Un", "ING-TR-FLOUR");
            await CreateIngredientAsync(definition, _sourceOu.Id, currentStock: 100, unitCost: 10);

            var exception = await Assert.ThrowsAsync<BusinessException>(async () =>
            {
                await _stockTransferAppService.CreateAsync(new CreateStockTransferDto
                {
                    DestinationOrganizationUnitId = _sourceOu.Id,
                    Lines = new() { new CreateStockTransferLineDto { IngredientDefinitionId = definition.Id, SentQuantity = 10, UnitCode = "kg" } }
                });
            });

            exception.Code.ShouldBe("Inventory:StockTransferSourceEqualsDestination");
        });
    }

    [Fact]
    public async Task Should_Throw_When_No_Lines()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var exception = await Assert.ThrowsAsync<BusinessException>(async () =>
            {
                await _stockTransferAppService.CreateAsync(new CreateStockTransferDto
                {
                    DestinationOrganizationUnitId = _destinationOu.Id,
                    Lines = new()
                });
            });

            exception.Code.ShouldBe("Inventory:StockTransferMustHaveAtLeastOneLine");
        });
    }

    #endregion

    #region Gönderim (REST-172)

    [Fact]
    public async Task Should_Reject_Send_When_Insufficient_Stock_And_Create_No_Transaction()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var definition = await CreateDefinitionAsync("Şeker", "ING-TR-SUGAR");
            var sourceIngredient = await CreateIngredientAsync(definition, _sourceOu.Id, currentStock: 5, unitCost: 10);

            var transfer = await CreateTransferAsync(definition.Id, sentQuantity: 10);

            var exception = await Assert.ThrowsAsync<BusinessException>(async () => await SendAsUserAsync(transfer.Id));
            exception.Code.ShouldBe("Inventory:BulkInsufficientStock");

            var reloadedSource = await _ingredientRepository.GetAsync(sourceIngredient.Id);
            reloadedSource.CurrentStock.ShouldBe(5m);

            var reloadedTransfer = await _stockTransferAppService.GetAsync(transfer.Id);
            reloadedTransfer.Status.ShouldBe(1); // Draft

            var transactionCount = await _stockTransactionRepository.CountAsync(t => t.IngredientId == sourceIngredient.Id);
            transactionCount.ShouldBe(0);
        });
    }

    [Fact]
    public async Task Should_Not_Increase_Destination_Stock_Until_Received()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var definition = await CreateDefinitionAsync("Tuz", "ING-TR-SALT");
            var sourceIngredient = await CreateIngredientAsync(definition, _sourceOu.Id, currentStock: 100, unitCost: 10);

            var transfer = await CreateTransferAsync(definition.Id, sentQuantity: 30);
            var sent = await SendAsUserAsync(transfer.Id);

            sent.Status.ShouldBe(2); // Sent

            var reloadedSource = await _ingredientRepository.GetAsync(sourceIngredient.Id);
            reloadedSource.CurrentStock.ShouldBe(70m);

            var destinationIngredient = await _ingredientRepository.FirstOrDefaultAsync(
                i => i.IngredientDefinitionId == definition.Id && i.OrganizationUnitId == _destinationOu.Id);

            // Henüz teslim alınmadı - hedefte ya hiç kayıt yok ya da varsa stok hâlâ 0 ("yolda").
            (destinationIngredient?.CurrentStock ?? 0).ShouldBe(0m);
        });
    }

    #endregion

    #region Teslim alma (REST-172)

    [Fact]
    public async Task Should_Increase_Destination_Stock_After_Receive()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var definition = await CreateDefinitionAsync("Karabiber", "ING-TR-PEPPER");
            await CreateIngredientAsync(definition, _sourceOu.Id, currentStock: 50, unitCost: 20);

            var transfer = await CreateTransferAsync(definition.Id, sentQuantity: 20);
            var sent = await SendAsUserAsync(transfer.Id);
            var lineId = sent.Lines.Single().Id;

            var received = await ReceiveAsUserAsync(transfer.Id, lineId, receivedQuantity: 20);

            received.Status.ShouldBe(3); // Received

            var destinationIngredient = await _ingredientRepository.FirstOrDefaultAsync(
                i => i.IngredientDefinitionId == definition.Id && i.OrganizationUnitId == _destinationOu.Id);

            destinationIngredient.ShouldNotBeNull();
            destinationIngredient!.CurrentStock.ShouldBe(20m);
        });
    }

    [Fact]
    public async Task Should_Not_Create_Duplicate_Ingredient_At_Destination_When_Already_Exists()
    {
        // OU filtresi testi: hedef şubede tanım için zaten bir
        // Ingredient kaydı varsa, GetOrCreateIngredientAsync(definitionId, destinationOuId) global
        // OU filtresine takılıp onu BULAMAYIP yeni bir kayıt açmaya kalkarsa, IX_Ingredients_
        // IngredientDefinitionId_OrganizationUnitId unique index'i duplicate key hatası fırlatır.
        await WithUnitOfWorkAsync(async () =>
        {
            var definition = await CreateDefinitionAsync("Zeytinyağı", "ING-TR-OIL");
            await CreateIngredientAsync(definition, _sourceOu.Id, currentStock: 50, unitCost: 100);
            var existingDestinationIngredient = await CreateIngredientAsync(definition, _destinationOu.Id, currentStock: 5, unitCost: 80);

            var transfer = await CreateTransferAsync(definition.Id, sentQuantity: 10);
            var sent = await SendAsUserAsync(transfer.Id);
            var lineId = sent.Lines.Single().Id;

            await ReceiveAsUserAsync(transfer.Id, lineId, receivedQuantity: 10);

            var destinationIngredients = await _ingredientRepository.GetListAsync(
                i => i.IngredientDefinitionId == definition.Id && i.OrganizationUnitId == _destinationOu.Id);

            destinationIngredients.Count.ShouldBe(1);
            destinationIngredients.Single().Id.ShouldBe(existingDestinationIngredient.Id);
            destinationIngredients.Single().CurrentStock.ShouldBe(15m); // 5 (mevcut) + 10 (teslim alınan)
        });
    }

    [Fact]
    public async Task Should_Update_Destination_UnitCost_With_Weighted_Average()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var definition = await CreateDefinitionAsync("Bal", "ING-TR-HONEY");
            await CreateIngredientAsync(definition, _sourceOu.Id, currentStock: 50, unitCost: 100);
            await CreateIngredientAsync(definition, _destinationOu.Id, currentStock: 10, unitCost: 60);

            var transfer = await CreateTransferAsync(definition.Id, sentQuantity: 10);
            var sent = await SendAsUserAsync(transfer.Id);
            var lineId = sent.Lines.Single().Id;

            await ReceiveAsUserAsync(transfer.Id, lineId, receivedQuantity: 10);

            var destinationIngredient = await _ingredientRepository.FirstOrDefaultAsync(
                i => i.IngredientDefinitionId == definition.Id && i.OrganizationUnitId == _destinationOu.Id);

            // Ağırlıklı ortalama: (10*60 + 10*100) / 20 = 80
            destinationIngredient.ShouldNotBeNull();
            destinationIngredient!.UnitCost.ShouldBe(80m);
            destinationIngredient.CurrentStock.ShouldBe(20m);
        });
    }

    [Fact]
    public async Task Should_Use_Cost_At_Send_Time_Not_Current_Source_Cost_At_Receive()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var definition = await CreateDefinitionAsync("Kahve", "ING-TR-COFFEE");
            var sourceIngredient = await CreateIngredientAsync(definition, _sourceOu.Id, currentStock: 50, unitCost: 50);

            var transfer = await CreateTransferAsync(definition.Id, sentQuantity: 10);
            var sent = await SendAsUserAsync(transfer.Id);
            var lineId = sent.Lines.Single().Id;

            // Gönderim SONRASI kaynağın maliyeti değişiyor - teslim alma bu YENİ maliyeti DEĞİL,
            // gönderim anında dondurulmuş (50) maliyeti kullanmalı.
            var reloadedSource = await _ingredientRepository.GetAsync(sourceIngredient.Id);
            reloadedSource.SetUnitCost(200, reloadedSource.Currency);
            await _ingredientRepository.UpdateAsync(reloadedSource, autoSave: true);

            await ReceiveAsUserAsync(transfer.Id, lineId, receivedQuantity: 10);

            var destinationIngredient = await _ingredientRepository.FirstOrDefaultAsync(
                i => i.IngredientDefinitionId == definition.Id && i.OrganizationUnitId == _destinationOu.Id);

            destinationIngredient.ShouldNotBeNull();
            destinationIngredient!.UnitCost.ShouldBe(50m); // 200 DEĞİL
        });
    }

    [Fact]
    public async Task Should_Report_Loss_On_Partial_Receive_Without_Double_Deducting_Stock()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var definition = await CreateDefinitionAsync("Fıstık", "ING-TR-PISTACHIO");
            var sourceIngredient = await CreateIngredientAsync(definition, _sourceOu.Id, currentStock: 100, unitCost: 40);

            var transfer = await CreateTransferAsync(definition.Id, sentQuantity: 20);
            var sent = await SendAsUserAsync(transfer.Id);
            var lineId = sent.Lines.Single().Id;

            // 20 gönderildi, yalnızca 18 teslim alındı - 2 birimlik transfer kaybı.
            var received = await ReceiveAsUserAsync(transfer.Id, lineId, receivedQuantity: 18);

            var line = received.Lines.Single();
            line.TransferLossQuantity.ShouldBe(2m);
            line.TransferLossAmount.ShouldBe(80m); // 2 * 40 (gönderim anındaki maliyet)

            var reloadedSource = await _ingredientRepository.GetAsync(sourceIngredient.Id);
            reloadedSource.CurrentStock.ShouldBe(80m); // 100 - 20 (yalnızca gönderimde, tek seferde düşüldü)

            var destinationIngredient = await _ingredientRepository.FirstOrDefaultAsync(
                i => i.IngredientDefinitionId == definition.Id && i.OrganizationUnitId == _destinationOu.Id);

            destinationIngredient.ShouldNotBeNull();
            destinationIngredient!.CurrentStock.ShouldBe(18m); // yalnızca fiilen ulaşan kadar - stok çift düşmüyor
        });
    }

    [Fact]
    public async Task Should_Reject_Receive_When_Quantity_Exceeds_Sent()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var definition = await CreateDefinitionAsync("Vanilya", "ING-TR-VANILLA");
            await CreateIngredientAsync(definition, _sourceOu.Id, currentStock: 50, unitCost: 30);

            var transfer = await CreateTransferAsync(definition.Id, sentQuantity: 10);
            var sent = await SendAsUserAsync(transfer.Id);
            var lineId = sent.Lines.Single().Id;

            var exception = await Assert.ThrowsAsync<BusinessException>(async () =>
                await ReceiveAsUserAsync(transfer.Id, lineId, receivedQuantity: 15));

            exception.Code.ShouldBe("Inventory:StockTransferReceivedQuantityExceedsSent");
        });
    }

    [Fact]
    public async Task Should_Link_Both_Transactions_To_Same_Transfer_Number()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var definition = await CreateDefinitionAsync("Reçel", "ING-TR-JAM");
            await CreateIngredientAsync(definition, _sourceOu.Id, currentStock: 30, unitCost: 15);

            var transfer = await CreateTransferAsync(definition.Id, sentQuantity: 10);
            var sent = await SendAsUserAsync(transfer.Id);
            var lineId = sent.Lines.Single().Id;

            await ReceiveAsUserAsync(transfer.Id, lineId, receivedQuantity: 10);

            var linkedTransactions = await _stockTransactionRepository.GetListAsync(t => t.ReferenceNumber == transfer.TransferNumber);

            linkedTransactions.Count.ShouldBe(2);
            linkedTransactions.ShouldContain(t => t.Quantity == -10m && t.Type == StockTransactionType.Transfer);
            linkedTransactions.ShouldContain(t => t.Quantity == 10m && t.Type == StockTransactionType.Transfer);
        });
    }

    /// <summary>Transferde parti hedef şubeye taşınır.</summary>
    [Fact]
    public async Task Should_Carry_Batch_Identity_To_Destination_On_Full_Receive()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var definition = await CreateDefinitionAsync("Süt", "ING-TR-MILK");
            var sourceIngredient = await CreateIngredientAsync(definition, _sourceOu.Id, currentStock: 0, unitCost: 0);

            var expiration = _clock.Now.Date.AddDays(10);
            await _inventoryManager.AddStockAsync(
                sourceIngredient.Id, quantity: 20, unitCode: "kg", type: StockTransactionType.Purchase,
                unitCost: 15m, batchNumber: "LOT-MILK-1", expirationDate: expiration);

            var transfer = await CreateTransferAsync(definition.Id, sentQuantity: 20);
            var sent = await SendAsUserAsync(transfer.Id);
            var lineId = sent.Lines.Single().Id;

            var destinationIngredientBefore = await _ingredientRepository.FirstOrDefaultAsync(
                i => i.IngredientDefinitionId == definition.Id && i.OrganizationUnitId == _destinationOu.Id);
            destinationIngredientBefore.ShouldBeNull();

            await ReceiveAsUserAsync(transfer.Id, lineId, receivedQuantity: 20);

            var destinationIngredient = await _ingredientRepository.FirstOrDefaultAsync(
                i => i.IngredientDefinitionId == definition.Id && i.OrganizationUnitId == _destinationOu.Id);
            destinationIngredient.ShouldNotBeNull();

            var destinationBatch = (await _stockBatchRepository.GetListAsync(
                b => b.IngredientId == destinationIngredient!.Id)).Single();

            destinationBatch.BatchNumber.ShouldBe("LOT-MILK-1");
            destinationBatch.ExpirationDate.ShouldBe(expiration);
            destinationBatch.Quantity.ShouldBe(20m);
        });
    }

    /// <summary>Kısmi teslimde (transfer kaybı) partiden yalnızca fiilen ulaşan kısım hedefe taşınmalı.</summary>
    [Fact]
    public async Task Should_Prorate_Batch_Quantity_On_Partial_Receive()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var definition = await CreateDefinitionAsync("Yoğurt", "ING-TR-YOGURT");
            var sourceIngredient = await CreateIngredientAsync(definition, _sourceOu.Id, currentStock: 0, unitCost: 0);

            var expiration = _clock.Now.Date.AddDays(7);
            await _inventoryManager.AddStockAsync(
                sourceIngredient.Id, quantity: 20, unitCode: "kg", type: StockTransactionType.Purchase,
                unitCost: 8m, batchNumber: "LOT-YOGURT-1", expirationDate: expiration);

            var transfer = await CreateTransferAsync(definition.Id, sentQuantity: 20);
            var sent = await SendAsUserAsync(transfer.Id);
            var lineId = sent.Lines.Single().Id;

            // 20 gönderildi, 18 teslim alındı (2 birim kayıp).
            await ReceiveAsUserAsync(transfer.Id, lineId, receivedQuantity: 18);

            var destinationIngredient = await _ingredientRepository.FirstOrDefaultAsync(
                i => i.IngredientDefinitionId == definition.Id && i.OrganizationUnitId == _destinationOu.Id);
            destinationIngredient.ShouldNotBeNull();

            var destinationBatch = (await _stockBatchRepository.GetListAsync(
                b => b.IngredientId == destinationIngredient!.Id)).Single();

            destinationBatch.BatchNumber.ShouldBe("LOT-YOGURT-1");
            destinationBatch.Quantity.ShouldBe(18m);
        });
    }

    #endregion

    #region İptal

    [Fact]
    public async Task Should_Allow_Cancel_From_Draft_By_Destination_Branch()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var definition = await CreateDefinitionAsync("Nane", "ING-TR-MINT");
            await CreateIngredientAsync(definition, _sourceOu.Id, currentStock: 10, unitCost: 5);

            var transfer = await CreateTransferAsync(definition.Id, sentQuantity: 5);
            var cancelled = await CancelAsDestinationAsync(transfer.Id);

            cancelled.Status.ShouldBe(4); // Cancelled
        });
    }

    [Fact]
    public async Task Should_Not_Allow_Cancel_After_Received()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var definition = await CreateDefinitionAsync("Kekik", "ING-TR-THYME");
            await CreateIngredientAsync(definition, _sourceOu.Id, currentStock: 10, unitCost: 5);

            var transfer = await CreateTransferAsync(definition.Id, sentQuantity: 5);
            var sent = await SendAsUserAsync(transfer.Id);
            var lineId = sent.Lines.Single().Id;

            await ReceiveAsUserAsync(transfer.Id, lineId, receivedQuantity: 5);

            var exception = await Assert.ThrowsAsync<BusinessException>(async () => await CancelAsDestinationAsync(transfer.Id));
            exception.Code.ShouldBe("Inventory:InvalidStockTransferStatusTransition");
        });
    }

    [Fact]
    public async Task Should_Record_Cancellation_Time_When_Cancelled()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var definition = await CreateDefinitionAsync("Anason", "ING-TR-ANISE");
            await CreateIngredientAsync(definition, _sourceOu.Id, currentStock: 10, unitCost: 5);
            var transfer = await CreateTransferAsync(definition.Id, sentQuantity: 4);
            await SendAsUserAsync(transfer.Id);
            var before = _clock.Now;

            await CancelAsDestinationAsync(transfer.Id);

            var stored = await GetRequiredService<IRepository<StockTransfer, Guid>>().GetAsync(transfer.Id);
            stored.CancelledAt.ShouldNotBeNull();
            stored.CancelledAt!.Value.ShouldBeGreaterThanOrEqualTo(before.AddSeconds(-1));
            stored.CancelledAt.Value.ShouldBeLessThanOrEqualTo(_clock.Now.AddSeconds(1));
        });
    }

    [Fact]
    public async Task Should_Restore_Source_Stock_In_Cloud_When_Source_Has_No_Box()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var definition = await CreateDefinitionAsync("Sumak", "ING-TR-SUMAC");
            var sourceIngredient = await CreateIngredientAsync(definition, _sourceOu.Id, currentStock: 10, unitCost: 5);
            var transfer = await CreateTransferAsync(definition.Id, sentQuantity: 4);
            await SendAsUserAsync(transfer.Id);

            await CancelAsDestinationAsync(transfer.Id);

            (await _ingredientRepository.GetAsync(sourceIngredient.Id)).CurrentStock.ShouldBe(10m);
        });
    }

    [Fact]
    public async Task Should_Cancel_Sent_Transfer_When_Source_Is_Boxed()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var definition = await CreateDefinitionAsync("Pul biber", "ING-TR-CHILI");
            await CreateIngredientAsync(definition, _sourceOu.Id, currentStock: 10, unitCost: 5);
            var transfer = await CreateTransferAsync(definition.Id, sentQuantity: 4);
            await SendAsUserAsync(transfer.Id);
            await GetRequiredService<BranchOperationStateManager>().AssignBranchAuthorityAsync(_sourceOu.Id, Guid.NewGuid());

            var cancelled = await CancelAsDestinationAsync(transfer.Id);

            cancelled.Status.ShouldBe((int)StockTransferStatus.Cancelled);
        });
    }

    [Fact]
    public async Task Should_Not_Write_Source_Card_When_Source_Is_Boxed()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var definition = await CreateDefinitionAsync("Karabiber", "ING-TR-PEPPER");
            var sourceIngredient = await CreateIngredientAsync(definition, _sourceOu.Id, currentStock: 10, unitCost: 5);
            var transfer = await CreateTransferAsync(definition.Id, sentQuantity: 4);
            await SendAsUserAsync(transfer.Id);
            await GetRequiredService<BranchOperationStateManager>().AssignBranchAuthorityAsync(_sourceOu.Id, Guid.NewGuid());
            var transactionsBefore = await _stockTransactionRepository.CountAsync(t => t.IngredientId == sourceIngredient.Id);

            await CancelAsDestinationAsync(transfer.Id);

            (await _ingredientRepository.GetAsync(sourceIngredient.Id)).CurrentStock.ShouldBe(6m);
            (await _stockTransactionRepository.CountAsync(t => t.IngredientId == sourceIngredient.Id)).ShouldBe(transactionsBefore);
        });
    }

    [Fact]
    public async Task Should_Cancel_Draft_Without_Writing_Source_Card_When_Source_Is_Boxed()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var definition = await CreateDefinitionAsync("Kimyon", "ING-TR-CUMIN");
            var sourceIngredient = await CreateIngredientAsync(definition, _sourceOu.Id, currentStock: 10, unitCost: 5);
            var transfer = await CreateTransferAsync(definition.Id, sentQuantity: 4);
            await GetRequiredService<BranchOperationStateManager>().AssignBranchAuthorityAsync(_sourceOu.Id, Guid.NewGuid());

            var cancelled = await CancelAsDestinationAsync(transfer.Id);

            cancelled.Status.ShouldBe((int)StockTransferStatus.Cancelled);
            (await _ingredientRepository.GetAsync(sourceIngredient.Id)).CurrentStock.ShouldBe(10m);
            (await _stockTransactionRepository.CountAsync(t => t.IngredientId == sourceIngredient.Id)).ShouldBe(0);
        });
    }

    [Fact]
    public async Task Should_Reject_Cancel_And_Keep_Sent_When_Source_Is_Cutover_Locked()
    {
        var transferId = Guid.Empty;
        await WithUnitOfWorkAsync(async () =>
        {
            var definition = await CreateDefinitionAsync("Zerdeçal", "ING-TR-TURMERIC");
            await CreateIngredientAsync(definition, _sourceOu.Id, currentStock: 10, unitCost: 5);
            var transfer = await CreateTransferAsync(definition.Id, sentQuantity: 4);
            await SendAsUserAsync(transfer.Id);
            await GetRequiredService<BranchOperationStateManager>().LockForCutoverAsync(_sourceOu.Id, Guid.NewGuid(), Guid.NewGuid());
            transferId = transfer.Id;
        });

        // Reddedilen iptal, istekteki gibi transaction'lı bir iş biriminde denenir. Test host'u transaction'ı
        // her yerde kapatır; içteki gerçek yönetici kullanılmazsa iptalin ara kaydı geri alınmaz.
        var exception = await Assert.ThrowsAsync<BusinessException>(async () =>
        {
            using var scope = ServiceProvider.CreateScope();
            Volo.Abp.Uow.IUnitOfWorkManager manager = scope.ServiceProvider.GetRequiredService<Volo.Abp.Uow.UnitOfWorkManager>();
            using var uow = manager.Begin(new Volo.Abp.Uow.AbpUnitOfWorkOptions { IsTransactional = true }, requiresNew: true);
            await CancelAsDestinationAsync(transferId);
            await uow.CompleteAsync();
        });
        exception.Code.ShouldBe(Restaurant.Shared.SharedErrorCodes.BranchCutoverLocked);

        await WithUnitOfWorkAsync(async () =>
        {
            var stored = await GetRequiredService<IRepository<StockTransfer, Guid>>().GetAsync(transferId);
            stored.Status.ShouldBe(StockTransferStatus.Sent);
        });
    }

    #endregion

    #region Şube yetkisi

    [Fact]
    public async Task Should_Reject_Send_When_Ambient_Branch_Is_Not_Source()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var definition = await CreateDefinitionAsync("Çay", "ING-TR-TEA");
            await CreateIngredientAsync(definition, _sourceOu.Id, currentStock: 20, unitCost: 5);

            var transfer = await CreateTransferAsync(definition.Id, sentQuantity: 5);

            var exception = await Assert.ThrowsAsync<BusinessException>(async () =>
                await AsBranchAsync(_destinationOu.Id, () => _stockTransferAppService.SendAsync(transfer.Id)));

            exception.Code.ShouldBe("Inventory:StockTransferOnlySourceBranchCanSend");
        });
    }

    [Fact]
    public async Task Should_Reject_Receive_When_Ambient_Branch_Is_Not_Destination()
    {
        // Kaynak şube gönderdikten SONRA belge üzerinde artık hiçbir işlem yapamaz - teslim alma
        // yalnızca hedef şubenin ambient OU'suyla yapılabilir.
        await WithUnitOfWorkAsync(async () =>
        {
            var definition = await CreateDefinitionAsync("Bulgur", "ING-TR-BULGUR");
            await CreateIngredientAsync(definition, _sourceOu.Id, currentStock: 20, unitCost: 5);

            var transfer = await CreateTransferAsync(definition.Id, sentQuantity: 5);
            var sent = await SendAsUserAsync(transfer.Id); // ambient hâlâ kaynak şubede kalıyor
            var lineId = sent.Lines.Single().Id;

            var exception = await Assert.ThrowsAsync<BusinessException>(async () =>
                await _stockTransferAppService.ReceiveAsync(transfer.Id, new ReceiveStockTransferDto
                {
                    Lines = new() { new ReceiveStockTransferLineDto { LineId = lineId, ReceivedQuantity = 5 } }
                }));

            exception.Code.ShouldBe("Inventory:StockTransferOnlyDestinationBranchCanReceive");
        });
    }

    [Fact]
    public async Task Should_Reject_Cancel_From_Source_Branch_Even_In_Draft()
    {
        // İptal her durumda yalnızca hedef şubenindir - kaynak şube kendi taslağını dahi tek
        // taraflı iptal edemez, karar hedefe bırakılır.
        await WithUnitOfWorkAsync(async () =>
        {
            var definition = await CreateDefinitionAsync("Mercimek", "ING-TR-LENTIL");
            await CreateIngredientAsync(definition, _sourceOu.Id, currentStock: 10, unitCost: 3);

            var transfer = await CreateTransferAsync(definition.Id, sentQuantity: 5);

            var exception = await Assert.ThrowsAsync<BusinessException>(async () => await _stockTransferAppService.CancelAsync(transfer.Id));
            exception.Code.ShouldBe("Inventory:StockTransferOnlyDestinationBranchCanCancel");
        });
    }

    #endregion

    #region Şube dondurulduğunda transfer engeli (REST-209)

    [Fact]
    public async Task Should_Reject_Send_When_Source_Branch_Is_Frozen()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var definition = await CreateDefinitionAsync("Tarçın", "ING-TR-CINNAMON");
            await CreateIngredientAsync(definition, _sourceOu.Id, currentStock: 50, unitCost: 20);

            var transfer = await CreateTransferAsync(definition.Id, sentQuantity: 20);

            var branchOperationStateManager = GetRequiredService<BranchOperationStateManager>();
            await branchOperationStateManager.FreezeAsync(
                _sourceOu.Id, BranchFreezeReason.StockCount, referenceId: null, Guid.NewGuid());

            var exception = await Assert.ThrowsAsync<BusinessException>(async () => await SendAsUserAsync(transfer.Id));

            exception.Code.ShouldBe("Shared:BranchOperation:StockFrozen");
        });
    }

    [Fact]
    public async Task Should_Reject_Receive_When_Destination_Branch_Is_Frozen()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var definition = await CreateDefinitionAsync("Muskat", "ING-TR-NUTMEG");
            await CreateIngredientAsync(definition, _sourceOu.Id, currentStock: 50, unitCost: 20);

            var transfer = await CreateTransferAsync(definition.Id, sentQuantity: 20);
            var sent = await SendAsUserAsync(transfer.Id);
            var lineId = sent.Lines.Single().Id;

            var branchOperationStateManager = GetRequiredService<BranchOperationStateManager>();
            await branchOperationStateManager.FreezeAsync(
                _destinationOu.Id, BranchFreezeReason.StockCount, referenceId: null, Guid.NewGuid());

            var exception = await Assert.ThrowsAsync<BusinessException>(async () =>
                await ReceiveAsUserAsync(transfer.Id, lineId, receivedQuantity: 20));

            exception.Code.ShouldBe("Shared:BranchOperation:StockFrozen");
        });
    }

    #endregion
}
