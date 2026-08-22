using System;
using System.Linq;
using System.Security.Claims;
using System.Threading.Tasks;
using Restaurant.Inventory.Dtos.GoodsReceiptDtos;
using Restaurant.Inventory.Dtos.PurchaseOrderDtos;
using Restaurant.Inventory.Dtos.SupplierDtos;
using Restaurant.Inventory.Entities;
using Restaurant.Inventory.Repositories;
using Restaurant.Inventory.Services;
using Restaurant.Inventory.Settings;
using Restaurant.Shared.Data;
using Restaurant.Shared.Enums;
using Restaurant.Shared.Organizations;
using Shouldly;
using Volo.Abp;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Identity;
using Volo.Abp.Security.Claims;
using Volo.Abp.SettingManagement;
using Volo.Abp.Users;
using Xunit;

namespace Restaurant.Inventory.Tests.ApplicationServices;

public class GoodsReceiptAppService_Tests : InventoryIntegrationTestBase
{
    private readonly IGoodsReceiptAppService _goodsReceiptAppService;
    private readonly IPurchaseOrderAppService _purchaseOrderAppService;
    private readonly ISupplierAppService _supplierAppService;
    private readonly IRepository<IngredientDefinition, Guid> _definitionRepository;
    private readonly IRepository<Ingredient, Guid> _ingredientRepository;
    private readonly IRepository<OrganizationUnit, Guid> _organizationUnitRepository;
    private readonly IStockBatchRepository _stockBatchRepository;
    private readonly ICurrentOrganizationUnit _currentOu;
    private readonly ICurrentPrincipalAccessor _currentPrincipalAccessor;
    private readonly ISettingManager _settingManager;

    private static int _identitySequence;
    private static int _nextOuCode = 1000;

    public GoodsReceiptAppService_Tests()
    {
        _goodsReceiptAppService = GetRequiredService<IGoodsReceiptAppService>();
        _purchaseOrderAppService = GetRequiredService<IPurchaseOrderAppService>();
        _supplierAppService = GetRequiredService<ISupplierAppService>();
        _definitionRepository = GetRequiredService<IRepository<IngredientDefinition, Guid>>();
        _ingredientRepository = GetRequiredService<IRepository<Ingredient, Guid>>();
        _organizationUnitRepository = GetRequiredService<IRepository<OrganizationUnit, Guid>>();
        _stockBatchRepository = GetRequiredService<IStockBatchRepository>();
        _currentOu = GetRequiredService<ICurrentOrganizationUnit>();
        _currentPrincipalAccessor = GetRequiredService<ICurrentPrincipalAccessor>();
        _settingManager = GetRequiredService<ISettingManager>();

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

    #region Helpers

    private async Task<Guid> CreateSupplierAsync(string title, string code)
    {
        var dto = await _supplierAppService.CreateAsync(new CreateSupplierDto
        {
            Title = title,
            Code = code,
            IdentityNumber = NextIdentityNumber()
        });

        return dto.Id;
    }

    private async Task<IngredientDefinition> CreateDefinitionAsync(string name, string code)
    {
        var definition = new IngredientDefinition(Guid.NewGuid(), name, code, UnitOfMeasure.Kilogram);
        return await _definitionRepository.InsertAsync(definition, autoSave: true);
    }

    /// <summary>
    /// Base unit'i gram olan, alış birimi kilogram olan (1kg=1000g, otomatik hesaplanan standart
    /// metrik dönüşüm) bir tanım - REST-159'un base-unit maliyet dönüşümü testleri için.
    /// </summary>
    private async Task<IngredientDefinition> CreateDefinitionWithKgPurchaseUnitOnGramBaseAsync(string name, string code)
    {
        var definition = new IngredientDefinition(Guid.NewGuid(), name, code, UnitOfMeasure.Gram);
        definition.AddUnitConversion(UnitOfMeasure.Kilogram, isForPurchase: true);
        return await _definitionRepository.InsertAsync(definition, autoSave: true);
    }

    private async Task<PurchaseOrderDto> CreateDraftOrderAsync(Guid supplierId)
    {
        return await _purchaseOrderAppService.CreateAsync(new CreatePurchaseOrderDto
        {
            SupplierId = supplierId,
            OrderDate = new DateTime(2026, 1, 1),
            Currency = "TRY"
        });
    }

    private AddPurchaseOrderLineDto NewLine(Guid definitionId, decimal quantity, decimal unitPrice, decimal taxRate, string purchaseUnitCode = "kg")
    {
        return new AddPurchaseOrderLineDto
        {
            IngredientDefinitionId = definitionId,
            Quantity = quantity,
            PurchaseUnitCode = purchaseUnitCode,
            UnitPrice = unitPrice,
            TaxRate = taxRate
        };
    }

    private CreateGoodsReceiptDto NewReceipt(Guid purchaseOrderId, string documentNumber, params CreateGoodsReceiptLineDto[] lines)
    {
        return new CreateGoodsReceiptDto
        {
            PurchaseOrderId = purchaseOrderId,
            ReceiptDate = new DateTime(2026, 1, 5),
            DocumentNumber = documentNumber,
            Lines = lines.ToList()
        };
    }

    private CreateGoodsReceiptLineDto ReceiptLine(
        int purchaseOrderLineId, decimal quantity, decimal unitPrice, decimal taxRate = 0,
        string batchNumber = null, DateTime? expirationDate = null)
    {
        return new CreateGoodsReceiptLineDto
        {
            PurchaseOrderLineId = purchaseOrderLineId,
            Quantity = quantity,
            UnitPrice = unitPrice,
            BatchNumber = batchNumber,
            ExpirationDate = expirationDate,
            TaxRate = taxRate
        };
    }

    /// <summary>Draft -> PendingApproval -> Approved -> Sent, mal kabule hazır sipariş üretir.</summary>
    private async Task<PurchaseOrderDto> MoveOrderToSentAsync(Guid orderId)
    {
        await _purchaseOrderAppService.SubmitForApprovalAsync(orderId);

        using (SetCurrentUser(Guid.NewGuid()))
        {
            await _purchaseOrderAppService.ApproveAsync(orderId);
        }

        return await _purchaseOrderAppService.MarkAsSentAsync(orderId);
    }

    private IDisposable SetCurrentUser(Guid userId)
    {
        var identity = new ClaimsIdentity();
        identity.AddClaim(new Claim(AbpClaimTypes.UserId, userId.ToString()));
        return _currentPrincipalAccessor.Change(new ClaimsPrincipal(identity));
    }

    private static string NextIdentityNumber()
    {
        var sequence = System.Threading.Interlocked.Increment(ref _identitySequence);
        return (40000000000L + sequence).ToString();
    }

    #endregion

    #region Kısmi kabul & otomatik kapanış (REST-158)

    [Fact]
    public async Task Should_Reduce_Remaining_Quantity_After_Partial_Receipt_Without_Closing_Order()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var supplierId = await CreateSupplierAsync("Partial Supplier", "SUP-GR-PARTIAL");
            var definition = await CreateDefinitionAsync("Un", "ING-GR-FLOUR");
            var order = await CreateDraftOrderAsync(supplierId);
            var withLine = await _purchaseOrderAppService.AddLineAsync(order.Id, NewLine(definition.Id, 10, 10, 0));
            var lineId = withLine.Lines.Single().Id;
            await MoveOrderToSentAsync(order.Id);

            await _goodsReceiptAppService.CreateAsync(
                NewReceipt(order.Id, "IRS-001", ReceiptLine(lineId, 4, 10)));

            var reloaded = await _purchaseOrderAppService.GetAsync(order.Id);
            var reloadedLine = reloaded.Lines.Single();

            reloadedLine.ReceivedQuantity.ShouldBe(4m);
            reloadedLine.RemainingQuantity.ShouldBe(6m);
            reloaded.Status.ShouldBe(4); // Sent - hâlâ tam kabul edilmedi
        });
    }

    /// <summary>bkz. REST-176 - mal kabulde girilen parti no/SKT, ilgili StockBatch'e yansımalı.</summary>
    [Fact]
    public async Task Should_Create_StockBatch_When_Receipt_Line_Has_BatchNumber_And_ExpirationDate()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var supplierId = await CreateSupplierAsync("Batch Supplier", "SUP-GR-BATCH");
            var definition = await CreateDefinitionAsync("Süt Tozu", "ING-GR-MILKPOWDER");
            var order = await CreateDraftOrderAsync(supplierId);
            var withLine = await _purchaseOrderAppService.AddLineAsync(order.Id, NewLine(definition.Id, 10, 20, 0));
            var lineId = withLine.Lines.Single().Id;
            await MoveOrderToSentAsync(order.Id);

            var expiration = new DateTime(2026, 6, 1);
            await _goodsReceiptAppService.CreateAsync(
                NewReceipt(order.Id, "IRS-BATCH-1", ReceiptLine(lineId, 10, 20, batchNumber: "LOT-MILKPOWDER-1", expirationDate: expiration)));

            var ingredient = await _ingredientRepository.FirstOrDefaultAsync(
                i => i.IngredientDefinitionId == definition.Id);
            ingredient.ShouldNotBeNull();

            var batch = (await _stockBatchRepository.GetListAsync(b => b.IngredientId == ingredient!.Id)).Single();
            batch.BatchNumber.ShouldBe("LOT-MILKPOWDER-1");
            batch.ExpirationDate.ShouldBe(expiration);
            batch.Quantity.ShouldBe(10m);
        });
    }

    [Fact]
    public async Task Should_Auto_Close_Order_When_All_Lines_Fully_Received_Across_Multiple_Receipts()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var supplierId = await CreateSupplierAsync("AutoClose Supplier", "SUP-GR-AUTOCLOSE");
            var definition = await CreateDefinitionAsync("Şeker", "ING-GR-SUGAR");
            var order = await CreateDraftOrderAsync(supplierId);
            var withLine = await _purchaseOrderAppService.AddLineAsync(order.Id, NewLine(definition.Id, 10, 10, 0));
            var lineId = withLine.Lines.Single().Id;
            await MoveOrderToSentAsync(order.Id);

            await _goodsReceiptAppService.CreateAsync(
                NewReceipt(order.Id, "IRS-001", ReceiptLine(lineId, 4, 10)));

            var afterFirst = await _purchaseOrderAppService.GetAsync(order.Id);
            afterFirst.Status.ShouldBe(4); // Sent

            await _goodsReceiptAppService.CreateAsync(
                NewReceipt(order.Id, "IRS-002", ReceiptLine(lineId, 6, 10)));

            var afterSecond = await _purchaseOrderAppService.GetAsync(order.Id);
            afterSecond.Status.ShouldBe(5); // Closed
            afterSecond.Lines.Single().RemainingQuantity.ShouldBe(0m);
        });
    }

    [Fact]
    public async Task Should_Allow_Over_Receipt_And_Flag_It_With_Warning()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var supplierId = await CreateSupplierAsync("OverReceipt Supplier", "SUP-GR-OVER");
            var definition = await CreateDefinitionAsync("Tuz", "ING-GR-SALT");
            var order = await CreateDraftOrderAsync(supplierId);
            var withLine = await _purchaseOrderAppService.AddLineAsync(order.Id, NewLine(definition.Id, 5, 10, 0));
            var lineId = withLine.Lines.Single().Id;
            await MoveOrderToSentAsync(order.Id);

            var receipt = await _goodsReceiptAppService.CreateAsync(
                NewReceipt(order.Id, "IRS-001", ReceiptLine(lineId, 8, 10)));

            receipt.Lines.Single().IsOverReceipt.ShouldBeTrue();
            receipt.Warnings.ShouldContain(w => w.Length > 0);

            var ingredient = await _ingredientRepository.FirstOrDefaultAsync(
                i => i.IngredientDefinitionId == definition.Id && i.OrganizationUnitId == _currentOu.Id!.Value);
            ingredient.ShouldNotBeNull();
            ingredient!.CurrentStock.ShouldBe(8m); // fazla miktar da stoka giriyor
        });
    }

    #endregion

    #region Fiyat sapması uyarısı (REST-158)

    [Fact]
    public async Task Should_Flag_Price_Deviation_Warning_When_Invoice_Price_Exceeds_Threshold()
    {
        try
        {
            await WithUnitOfWorkAsync(async () =>
            {
                await _settingManager.SetForCurrentTenantAsync(InventorySettings.PriceDeviationWarningThreshold, "5");
            });

            await WithUnitOfWorkAsync(async () =>
            {
                var supplierId = await CreateSupplierAsync("Deviation Supplier", "SUP-GR-DEV");
                var definition = await CreateDefinitionAsync("Zeytinyağı", "ING-GR-OIL");
                var order = await CreateDraftOrderAsync(supplierId);
                var withLine = await _purchaseOrderAppService.AddLineAsync(order.Id, NewLine(definition.Id, 5, 10, 0));
                var lineId = withLine.Lines.Single().Id;
                await MoveOrderToSentAsync(order.Id);

                // %20 sapma (10 -> 12), %5 eşiğin üzerinde
                var receipt = await _goodsReceiptAppService.CreateAsync(
                    NewReceipt(order.Id, "IRS-001", ReceiptLine(lineId, 5, 12)));

                receipt.Lines.Single().PriceDeviationPercent.ShouldBe(20.00m);
                receipt.Warnings.ShouldContain(w => w.Length > 0);
            });
        }
        finally
        {
            await WithUnitOfWorkAsync(async () =>
            {
                await _settingManager.SetForCurrentTenantAsync(InventorySettings.PriceDeviationWarningThreshold, "10");
            });
        }
    }

    [Fact]
    public async Task Should_Not_Flag_Price_Deviation_Warning_When_Within_Default_Threshold()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var supplierId = await CreateSupplierAsync("NoDeviation Supplier", "SUP-GR-NODEV");
            var definition = await CreateDefinitionAsync("Pirinç", "ING-GR-RICE");
            var order = await CreateDraftOrderAsync(supplierId);
            var withLine = await _purchaseOrderAppService.AddLineAsync(order.Id, NewLine(definition.Id, 5, 10, 0));
            var lineId = withLine.Lines.Single().Id;
            await MoveOrderToSentAsync(order.Id);

            // %2 sapma, varsayılan %10 eşiğin altında
            var receipt = await _goodsReceiptAppService.CreateAsync(
                NewReceipt(order.Id, "IRS-001", ReceiptLine(lineId, 5, 10.2m)));

            receipt.Warnings.ShouldBeEmpty();
        });
    }

    #endregion

    #region Stok/maliyet güncellemesi (REST-159)

    [Fact]
    public async Task Should_Write_Actual_Invoice_Price_Not_Order_Price_To_Ingredient_Cost()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var supplierId = await CreateSupplierAsync("InvoicePrice Supplier", "SUP-GR-INV");
            var definition = await CreateDefinitionAsync("Domates", "ING-GR-TOMATO");
            var order = await CreateDraftOrderAsync(supplierId);
            // Sipariş fiyatı 10, fatura fiyatı 15 olacak
            var withLine = await _purchaseOrderAppService.AddLineAsync(order.Id, NewLine(definition.Id, 5, 10, 0));
            var lineId = withLine.Lines.Single().Id;
            await MoveOrderToSentAsync(order.Id);

            await _goodsReceiptAppService.CreateAsync(
                NewReceipt(order.Id, "IRS-001", ReceiptLine(lineId, 5, 15)));

            var ingredient = await _ingredientRepository.FirstOrDefaultAsync(
                i => i.IngredientDefinitionId == definition.Id && i.OrganizationUnitId == _currentOu.Id!.Value);

            ingredient.ShouldNotBeNull();
            ingredient!.UnitCost.ShouldBe(15m); // sipariş fiyatı (10) değil, fatura fiyatı (15)
        });
    }

    [Fact]
    public async Task Should_Convert_UnitCost_To_BaseUnit_When_Purchase_Unit_Differs_From_Base_Unit()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var supplierId = await CreateSupplierAsync("BaseUnit Supplier", "SUP-GR-BASEUNIT");
            // Base unit: gram. Alış birimi: kg (1kg = 1000g).
            var definition = await CreateDefinitionWithKgPurchaseUnitOnGramBaseAsync("Tarçın", "ING-GR-CINNAMON");
            var order = await CreateDraftOrderAsync(supplierId);
            // 2 kg @ 20 TL/kg (KDV hariç)
            var withLine = await _purchaseOrderAppService.AddLineAsync(
                order.Id, NewLine(definition.Id, 2, 20, 0, purchaseUnitCode: "kg"));
            var lineId = withLine.Lines.Single().Id;
            await MoveOrderToSentAsync(order.Id);

            await _goodsReceiptAppService.CreateAsync(
                NewReceipt(order.Id, "IRS-001", ReceiptLine(lineId, 2, 20)));

            var ingredient = await _ingredientRepository.FirstOrDefaultAsync(
                i => i.IngredientDefinitionId == definition.Id && i.OrganizationUnitId == _currentOu.Id!.Value);

            ingredient.ShouldNotBeNull();
            // 2 kg = 2000 g stoka girmeli
            ingredient!.CurrentStock.ShouldBe(2000m);
            // 20 TL/kg = 0.02 TL/g olarak maliyete yazılmalı - alış birimi fiyatı DOĞRUDAN
            // geçilseydi (20) maliyet 1000 kat yanlış olurdu (bkz. REST-159).
            ingredient.UnitCost.ShouldBe(0.02m);
        });
    }

    #endregion

    #region Doğrulama / durum koruması

    [Fact]
    public async Task Should_Throw_When_PurchaseOrder_Is_Not_In_Sent_Status()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var supplierId = await CreateSupplierAsync("NotSent Supplier", "SUP-GR-NOTSENT");
            var definition = await CreateDefinitionAsync("Karabiber", "ING-GR-PEPPER");
            var order = await CreateDraftOrderAsync(supplierId);
            var withLine = await _purchaseOrderAppService.AddLineAsync(order.Id, NewLine(definition.Id, 5, 10, 0));
            var lineId = withLine.Lines.Single().Id;
            // Sipariş hâlâ Draft - Sent'e taşınmadı

            var exception = await Assert.ThrowsAsync<BusinessException>(async () =>
            {
                await _goodsReceiptAppService.CreateAsync(
                    NewReceipt(order.Id, "IRS-001", ReceiptLine(lineId, 5, 10)));
            });

            exception.Code.ShouldBe("Inventory:PurchaseOrderNotInReceivableStatus");
        });
    }

    [Fact]
    public async Task Should_Throw_When_PurchaseOrderLineId_Does_Not_Belong_To_Order()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var supplierId = await CreateSupplierAsync("BadLine Supplier", "SUP-GR-BADLINE");
            var definition = await CreateDefinitionAsync("Nane", "ING-GR-MINT");
            var order = await CreateDraftOrderAsync(supplierId);
            await _purchaseOrderAppService.AddLineAsync(order.Id, NewLine(definition.Id, 5, 10, 0));
            await MoveOrderToSentAsync(order.Id);

            var exception = await Assert.ThrowsAsync<BusinessException>(async () =>
            {
                await _goodsReceiptAppService.CreateAsync(
                    NewReceipt(order.Id, "IRS-001", ReceiptLine(999999, 5, 10)));
            });

            exception.Code.ShouldBe("Inventory:GoodsReceiptLineNotFoundOnPurchaseOrder");
        });
    }

    [Fact]
    public async Task Should_Throw_When_No_Lines_Provided()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var supplierId = await CreateSupplierAsync("EmptyReceipt Supplier", "SUP-GR-EMPTY");
            var definition = await CreateDefinitionAsync("Kekik", "ING-GR-THYME");
            var order = await CreateDraftOrderAsync(supplierId);
            await _purchaseOrderAppService.AddLineAsync(order.Id, NewLine(definition.Id, 5, 10, 0));
            await MoveOrderToSentAsync(order.Id);

            var exception = await Assert.ThrowsAsync<BusinessException>(async () =>
            {
                await _goodsReceiptAppService.CreateAsync(NewReceipt(order.Id, "IRS-001"));
            });

            exception.Code.ShouldBe("Inventory:GoodsReceiptMustHaveAtLeastOneLine");
        });
    }

    [Fact]
    public async Task Should_Throw_When_Same_PurchaseOrderLine_Appears_Twice_In_Same_Receipt()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var supplierId = await CreateSupplierAsync("DupLine Supplier", "SUP-GR-DUP");
            var definition = await CreateDefinitionAsync("Kimyon", "ING-GR-CUMIN");
            var order = await CreateDraftOrderAsync(supplierId);
            var withLine = await _purchaseOrderAppService.AddLineAsync(order.Id, NewLine(definition.Id, 10, 10, 0));
            var lineId = withLine.Lines.Single().Id;
            await MoveOrderToSentAsync(order.Id);

            var exception = await Assert.ThrowsAsync<BusinessException>(async () =>
            {
                await _goodsReceiptAppService.CreateAsync(
                    NewReceipt(order.Id, "IRS-001", ReceiptLine(lineId, 2, 10), ReceiptLine(lineId, 3, 10)));
            });

            exception.Code.ShouldBe("Inventory:DuplicateGoodsReceiptLineForPurchaseOrderLine");
        });
    }

    [Fact]
    public async Task Should_Prevent_Cancel_After_Partial_Receipt()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var supplierId = await CreateSupplierAsync("CancelBlock Supplier", "SUP-GR-CANCELBLOCK");
            var definition = await CreateDefinitionAsync("Sarımsak", "ING-GR-GARLIC");
            var order = await CreateDraftOrderAsync(supplierId);
            var withLine = await _purchaseOrderAppService.AddLineAsync(order.Id, NewLine(definition.Id, 10, 10, 0));
            var lineId = withLine.Lines.Single().Id;
            await MoveOrderToSentAsync(order.Id);

            await _goodsReceiptAppService.CreateAsync(
                NewReceipt(order.Id, "IRS-001", ReceiptLine(lineId, 3, 10)));

            var exception = await Assert.ThrowsAsync<BusinessException>(async () =>
            {
                await _purchaseOrderAppService.CancelAsync(order.Id);
            });

            exception.Code.ShouldBe("Inventory:PurchaseOrderHasReceivedGoods");
        });
    }

    #endregion

    #region Şube dondurulduğunda mal kabul engeli (REST-209)

    [Fact]
    public async Task Should_Reject_GoodsReceipt_When_Branch_Is_Frozen()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var supplierId = await CreateSupplierAsync("Frozen Supplier", "SUP-GR-FROZEN");
            var definition = await CreateDefinitionAsync("Zeytin", "ING-GR-OLIVE");
            var order = await CreateDraftOrderAsync(supplierId);
            var withLine = await _purchaseOrderAppService.AddLineAsync(order.Id, NewLine(definition.Id, 10, 10, 0));
            var lineId = withLine.Lines.Single().Id;
            await MoveOrderToSentAsync(order.Id);

            var branchOperationStateManager = GetRequiredService<BranchOperationStateManager>();
            await branchOperationStateManager.FreezeAsync(
                _currentOu.Id!.Value, BranchFreezeReason.StockCount, referenceId: null, Guid.NewGuid());

            var exception = await Assert.ThrowsAsync<BusinessException>(async () =>
            {
                await _goodsReceiptAppService.CreateAsync(
                    NewReceipt(order.Id, "IRS-FROZEN-001", ReceiptLine(lineId, 4, 10)));
            });

            exception.Code.ShouldBe("Shared:BranchOperation:StockFrozen");
        });
    }

    #endregion
}
