using System;
using System.Linq;
using System.Security.Claims;
using System.Threading.Tasks;
using Restaurant.Inventory.Dtos.GoodsReceiptDtos;
using Restaurant.Inventory.Dtos.PurchaseOrderDtos;
using Restaurant.Inventory.Dtos.SupplierDtos;
using Restaurant.Inventory.Dtos.SupplierReturnDtos;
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
using Xunit;

namespace Restaurant.Inventory.Tests.ApplicationServices;

/// <summary>
/// SupplierReturnAppService (bkz. REST-196): tedarikçiye iade akışının GoodsReceipt'in tek adımlı
/// deseniyle (Draft/Approve yok) çalıştığını, kabul edilen miktarı aşamadığını, iade nedeninin
/// zorunlu olduğunu ve en kritik noktayı - değerlemenin İADE ANINDAKİ ağırlıklı ortalama DEĞİL,
/// malın KABUL EDİLDİĞİ fiyat üzerinden yapıldığını, Ingredient.UnitCost'un buna göre YENİDEN
/// hesaplandığını - doğrular.
/// </summary>
public class SupplierReturnAppService_Tests : InventoryIntegrationTestBase
{
    private readonly ISupplierReturnAppService _supplierReturnAppService;
    private readonly IGoodsReceiptAppService _goodsReceiptAppService;
    private readonly IPurchaseOrderAppService _purchaseOrderAppService;
    private readonly ISupplierAppService _supplierAppService;
    private readonly IRepository<IngredientDefinition, Guid> _definitionRepository;
    private readonly IRepository<Ingredient, Guid> _ingredientRepository;
    private readonly IStockTransactionRepository _stockTransactionRepository;
    private readonly IRepository<OrganizationUnit, Guid> _organizationUnitRepository;
    private readonly ICurrentOrganizationUnit _currentOu;
    private readonly ICurrentPrincipalAccessor _currentPrincipalAccessor;

    private static int _identitySequence;
    private static int _nextOuCode = 5000;

    public SupplierReturnAppService_Tests()
    {
        _supplierReturnAppService = GetRequiredService<ISupplierReturnAppService>();
        _goodsReceiptAppService = GetRequiredService<IGoodsReceiptAppService>();
        _purchaseOrderAppService = GetRequiredService<IPurchaseOrderAppService>();
        _supplierAppService = GetRequiredService<ISupplierAppService>();
        _definitionRepository = GetRequiredService<IRepository<IngredientDefinition, Guid>>();
        _ingredientRepository = GetRequiredService<IRepository<Ingredient, Guid>>();
        _stockTransactionRepository = GetRequiredService<IStockTransactionRepository>();
        _organizationUnitRepository = GetRequiredService<IRepository<OrganizationUnit, Guid>>();
        _currentOu = GetRequiredService<ICurrentOrganizationUnit>();
        _currentPrincipalAccessor = GetRequiredService<ICurrentPrincipalAccessor>();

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

    /// <summary>
    /// bkz. StockCountAppService_Tests/OrderSuggestionAppService_Tests'teki aynı gerekçe: paylaşılan
    /// static UnitOfMeasure.Kilogram, aynı UoW'de birden fazla IngredientDefinition'a atanınca EF
    /// owned-entity değişiklik izleyicisini şaşırtıyor - bu yüzden her tanım için TAZE bir örnek.
    /// </summary>
    private async Task<IngredientDefinition> CreateDefinitionAsync(string name, string code)
    {
        var baseUnit = new UnitOfMeasure("kg", "Kilogram", UnitType.Weight);
        var definition = new IngredientDefinition(Guid.NewGuid(), name, code, baseUnit);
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

    private AddPurchaseOrderLineDto NewLine(Guid definitionId, decimal quantity, decimal unitPrice, decimal taxRate = 0, string purchaseUnitCode = "kg")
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

    /// <summary>Draft -> PendingApproval -> Approved -> Sent, mal kabule hazır sipariş üretir (bkz. GoodsReceiptAppService_Tests).</summary>
    private async Task<PurchaseOrderDto> MoveOrderToSentAsync(Guid orderId)
    {
        await _purchaseOrderAppService.SubmitForApprovalAsync(orderId);

        using (SetCurrentUser(Guid.NewGuid()))
        {
            await _purchaseOrderAppService.ApproveAsync(orderId);
        }

        return await _purchaseOrderAppService.MarkAsSentAsync(orderId);
    }

    /// <summary>Tedarikçi + tanım + sipariş + mal kabul zincirini tek çağrıda kurar; dönen (SupplierId, GoodsReceiptLineId, IngredientDefinitionId) tedarikçiye iade testleri için yeterlidir.</summary>
    private async Task<(Guid SupplierId, Guid GoodsReceiptId, int GoodsReceiptLineId, Guid DefinitionId)> SeedGoodsReceiptAsync(
        string namePrefix, decimal orderedQuantity, decimal receivedQuantity, decimal unitPrice)
    {
        var supplierId = await CreateSupplierAsync($"{namePrefix} Supplier", $"SUP-SR-{namePrefix}");
        var definition = await CreateDefinitionAsync($"{namePrefix} Malzeme", $"ING-SR-{namePrefix}");
        var order = await CreateDraftOrderAsync(supplierId);
        var withLine = await _purchaseOrderAppService.AddLineAsync(order.Id, NewLine(definition.Id, orderedQuantity, unitPrice));
        var poLineId = withLine.Lines.Single().Id;
        await MoveOrderToSentAsync(order.Id);

        var receipt = await _goodsReceiptAppService.CreateAsync(new CreateGoodsReceiptDto
        {
            PurchaseOrderId = order.Id,
            ReceiptDate = new DateTime(2026, 1, 5),
            DocumentNumber = $"IRS-SR-{namePrefix}",
            Lines =
            {
                new CreateGoodsReceiptLineDto { PurchaseOrderLineId = poLineId, Quantity = receivedQuantity, UnitPrice = unitPrice, TaxRate = 0 }
            }
        });

        return (supplierId, receipt.Id, receipt.Lines.Single().Id, definition.Id);
    }

    private CreateSupplierReturnDto NewReturn(Guid goodsReceiptId, string documentNumber, params CreateSupplierReturnLineDto[] lines)
    {
        return new CreateSupplierReturnDto
        {
            GoodsReceiptId = goodsReceiptId,
            ReturnDate = new DateTime(2026, 1, 10),
            DocumentNumber = documentNumber,
            Lines = lines.ToList()
        };
    }

    private static CreateSupplierReturnLineDto ReturnLine(
        int goodsReceiptLineId, decimal quantity,
        SupplierReturnReasonType reason = SupplierReturnReasonType.Damaged, string? reasonNote = null)
    {
        return new CreateSupplierReturnLineDto
        {
            GoodsReceiptLineId = goodsReceiptLineId,
            Quantity = quantity,
            ReasonType = reason,
            ReasonNote = reasonNote
        };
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
        return (60000000000L + sequence).ToString();
    }

    #endregion

    #region Replay'de stok kararı (REST-341, spec 0003)

    /// <summary>
    /// 20 kg kabul edilmiş, sonra bulutun bakiyesi kutudan ayrışıp 2 kg'a inmiş (ör. portaldan
    /// kutuya yönlendirilmeden yazılan fire). Eksi stok ayarı kapalı.
    /// </summary>
    private async Task<(Guid GoodsReceiptId, int LineId, Guid DefinitionId)> SeedDivergedStockAsync(string prefix)
    {
        var (_, goodsReceiptId, lineId, definitionId) = await SeedGoodsReceiptAsync(prefix, orderedQuantity: 20, receivedQuantity: 20, unitPrice: 10);
        var ingredient = (await _ingredientRepository.FirstOrDefaultAsync(i => i.IngredientDefinitionId == definitionId))!;
        ingredient.AdjustStock(-18m, "Bulutta ayrışmış bakiye");
        await _ingredientRepository.UpdateAsync(ingredient, autoSave: true);
        return (goodsReceiptId, lineId, definitionId);
    }

    /// <summary>CB-4d: kutunun onayladığı iade replay'de, bulut bakiyesi yetmese de kabul edilir.</summary>
    [Fact]
    public async Task Should_Accept_Return_With_Insufficient_Stock_During_Replay()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var (goodsReceiptId, lineId, definitionId) = await SeedDivergedStockAsync("RPL");

            using (GetRequiredService<Restaurant.Shared.Sync.IReplayContext>().Change(new Restaurant.Shared.Sync.ReplayOperation(
                       Guid.NewGuid(), Guid.NewGuid(), DateTime.Now, System.Text.Json.JsonSerializer.SerializeToElement(new { }))))
            {
                await _supplierReturnAppService.CreateAsync(NewReturn(goodsReceiptId, "SR-RPL", ReturnLine(lineId, 5)));
            }

            (await _ingredientRepository.FirstOrDefaultAsync(i => i.IngredientDefinitionId == definitionId))!
                .CurrentStock.ShouldBe(-3m);
        });
    }

    /// <summary>PB-7: replay dışında yetersiz stokta iade bugünkü gibi reddedilir.</summary>
    [Fact]
    public async Task Should_Reject_Return_With_Insufficient_Stock_Outside_Replay()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var (goodsReceiptId, lineId, _) = await SeedDivergedStockAsync("NRP");

            var exception = await Should.ThrowAsync<BusinessException>(() =>
                _supplierReturnAppService.CreateAsync(NewReturn(goodsReceiptId, "SR-NRP", ReturnLine(lineId, 5))));

            exception.Code.ShouldBe(InventoryErrorCodes.InsufficientStock);
        });
    }

    #endregion

    #region Başarılı iade ve değerleme (REST-196)

    [Fact]
    public async Task Should_Decrease_Stock_And_Value_At_Receipt_Price_Not_Current_Average()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            // Kabul fiyatı 10 TL/kg, 20kg kabul edildi (stok=20, UnitCost=10).
            var (_, goodsReceiptId, lineId, definitionId) = await SeedGoodsReceiptAsync("VAL", orderedQuantity: 20, receivedQuantity: 20, unitPrice: 10);

            // Aradan başka bir alış geçip ortalama maliyet değişse bile (burada basitlik için
            // atlanıyor - tek alış senaryosu), iade YİNE DE kabul fiyatını (10) kullanmalı.
            var result = await _supplierReturnAppService.CreateAsync(
                NewReturn(goodsReceiptId, "SR-001", ReturnLine(lineId, 5)));

            result.TotalAmount.ShouldBe(50m); // 5 * 10
            result.Lines.Single().UnitCostAtReceipt.ShouldBe(10m);

            var ingredient = await _ingredientRepository.FirstOrDefaultAsync(i => i.IngredientDefinitionId == definitionId);
            ingredient.ShouldNotBeNull();
            ingredient!.CurrentStock.ShouldBe(15m); // 20 - 5

            var transaction = (await _stockTransactionRepository.GetListAsync(ingredientId: ingredient.Id, type: StockTransactionType.SupplierReturn)).Single();
            transaction.Quantity.ShouldBe(-5m);
            transaction.UnitCost.ShouldBe(10m); // güncel ortalama DEĞİL, kabul fiyatı
        });
    }

    /// <summary>
    /// Ters ağırlıklı ortalama formülünün ELLE hesaplanmış beklenen değerle doğrulanması: 20kg @10
    /// (değer=200) kabul edildikten sonra 10kg @30'luk BAŞKA bir alışla ortalama (200+300)/30=~16.67
    /// olur; 5kg iade (kabul fiyatı 10 ile, değer=50) sonrası kalan değer 500-50=450, kalan stok
    /// 25kg -> yeni ortalama 450/25=18.
    /// </summary>
    [Fact]
    public async Task Should_Recalculate_UnitCost_Using_Reverse_Weighted_Average_Formula()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var (supplierId, goodsReceiptId, lineId, definitionId) = await SeedGoodsReceiptAsync("REV", orderedQuantity: 20, receivedQuantity: 20, unitPrice: 10);

            // İkinci bir sipariş+kabul ile AYNI malzemeden 10kg @ 30 TL daha alınıyor.
            var order2 = await CreateDraftOrderAsync(supplierId);
            var withLine2 = await _purchaseOrderAppService.AddLineAsync(order2.Id, NewLine(definitionId, 10, 30));
            var poLine2Id = withLine2.Lines.Single().Id;
            await MoveOrderToSentAsync(order2.Id);
            await _goodsReceiptAppService.CreateAsync(new CreateGoodsReceiptDto
            {
                PurchaseOrderId = order2.Id,
                ReceiptDate = new DateTime(2026, 1, 6),
                DocumentNumber = "IRS-SR-REV-2",
                Lines = { new CreateGoodsReceiptLineDto { PurchaseOrderLineId = poLine2Id, Quantity = 10, UnitPrice = 30, TaxRate = 0 } }
            });

            var ingredientBefore = await _ingredientRepository.FirstOrDefaultAsync(i => i.IngredientDefinitionId == definitionId);
            ingredientBefore!.CurrentStock.ShouldBe(30m); // 20 + 10
            ingredientBefore.UnitCost.ShouldBe((200m + 300m) / 30m); // ~16.67

            // İLK kabulün (fiyatı 10) 5kg'ı iade ediliyor.
            await _supplierReturnAppService.CreateAsync(
                NewReturn(goodsReceiptId, "SR-REV-1", ReturnLine(lineId, 5)));

            var ingredientAfter = await _ingredientRepository.GetAsync(ingredientBefore.Id);
            ingredientAfter.CurrentStock.ShouldBe(25m); // 30 - 5
            ingredientAfter.UnitCost.ShouldBe(18m); // (500 - 50) / 25
        });
    }

    #endregion

    #region Miktar sınırı (REST-196)

    [Fact]
    public async Task Should_Throw_When_Return_Quantity_Exceeds_Received_In_Single_Document()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var (_, goodsReceiptId, lineId, _) = await SeedGoodsReceiptAsync("OVER1", orderedQuantity: 10, receivedQuantity: 10, unitPrice: 5);

            var exception = await Assert.ThrowsAsync<BusinessException>(async () =>
            {
                await _supplierReturnAppService.CreateAsync(
                    NewReturn(goodsReceiptId, "SR-OVER-1", ReturnLine(lineId, 11)));
            });

            exception.Code.ShouldBe("Inventory:SupplierReturnQuantityExceedsReceived");
        });
    }

    [Fact]
    public async Task Should_Throw_When_Cumulative_Return_Quantity_Across_Documents_Exceeds_Received()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var (_, goodsReceiptId, lineId, _) = await SeedGoodsReceiptAsync("OVER2", orderedQuantity: 10, receivedQuantity: 10, unitPrice: 5);

            await _supplierReturnAppService.CreateAsync(
                NewReturn(goodsReceiptId, "SR-OVER-2A", ReturnLine(lineId, 6)));

            // İlk belge 6 iade etti, kalan 4; bu ikinci belge 5 istiyor -> toplamda 11, aşım.
            var exception = await Assert.ThrowsAsync<BusinessException>(async () =>
            {
                await _supplierReturnAppService.CreateAsync(
                    NewReturn(goodsReceiptId, "SR-OVER-2B", ReturnLine(lineId, 5)));
            });

            exception.Code.ShouldBe("Inventory:SupplierReturnQuantityExceedsReceived");
        });
    }

    #endregion

    #region İade nedeni zorunluluğu (REST-196)

    [Fact]
    public async Task Should_Throw_When_Other_Reason_Has_No_Note()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var (_, goodsReceiptId, lineId, _) = await SeedGoodsReceiptAsync("REASON", orderedQuantity: 10, receivedQuantity: 10, unitPrice: 5);

            var exception = await Assert.ThrowsAsync<BusinessException>(async () =>
            {
                await _supplierReturnAppService.CreateAsync(
                    NewReturn(goodsReceiptId, "SR-REASON-1", ReturnLine(lineId, 2, SupplierReturnReasonType.Other, reasonNote: null)));
            });

            exception.Code.ShouldBe("Inventory:SupplierReturnReasonNoteRequired");
        });
    }

    [Fact]
    public async Task Should_Succeed_When_Other_Reason_Has_Note()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var (_, goodsReceiptId, lineId, _) = await SeedGoodsReceiptAsync("REASONOK", orderedQuantity: 10, receivedQuantity: 10, unitPrice: 5);

            var result = await _supplierReturnAppService.CreateAsync(
                NewReturn(goodsReceiptId, "SR-REASONOK-1", ReturnLine(lineId, 2, SupplierReturnReasonType.Other, reasonNote: "Tedarikçiyle telefonda anlaşıldı")));

            result.Lines.Single().ReasonNote.ShouldBe("Tedarikçiyle telefonda anlaşıldı");
        });
    }

    [Fact]
    public async Task Should_Throw_When_Same_GoodsReceiptLine_Appears_Twice_In_Same_Document()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var (_, goodsReceiptId, lineId, _) = await SeedGoodsReceiptAsync("DUP", orderedQuantity: 10, receivedQuantity: 10, unitPrice: 5);

            var exception = await Assert.ThrowsAsync<BusinessException>(async () =>
            {
                await _supplierReturnAppService.CreateAsync(
                    NewReturn(goodsReceiptId, "SR-DUP-1", ReturnLine(lineId, 2), ReturnLine(lineId, 3)));
            });

            exception.Code.ShouldBe("Inventory:DuplicateSupplierReturnLineForGoodsReceiptLine");
        });
    }

    #endregion

    #region Tedarikçi bazlı raporlama (REST-196)

    [Fact]
    public async Task Should_Summarize_Return_Amount_By_Supplier()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var (supplierAId, receiptAId, lineAId, _) = await SeedGoodsReceiptAsync("SUMA", orderedQuantity: 10, receivedQuantity: 10, unitPrice: 10);
            var (supplierBId, receiptBId, lineBId, _) = await SeedGoodsReceiptAsync("SUMB", orderedQuantity: 10, receivedQuantity: 10, unitPrice: 20);

            await _supplierReturnAppService.CreateAsync(NewReturn(receiptAId, "SR-SUMA-1", ReturnLine(lineAId, 2))); // 20
            await _supplierReturnAppService.CreateAsync(NewReturn(receiptAId, "SR-SUMA-2", ReturnLine(lineAId, 1))); // 10
            await _supplierReturnAppService.CreateAsync(NewReturn(receiptBId, "SR-SUMB-1", ReturnLine(lineBId, 3))); // 60

            var summary = await _supplierReturnAppService.GetSummaryBySupplierAsync(new GetSupplierReturnSummaryDto());

            var supplierA = summary.Single(s => s.SupplierId == supplierAId);
            supplierA.ReturnCount.ShouldBe(2);
            supplierA.TotalAmount.ShouldBe(30m);

            var supplierB = summary.Single(s => s.SupplierId == supplierBId);
            supplierB.ReturnCount.ShouldBe(1);
            supplierB.TotalAmount.ShouldBe(60m);
        });
    }

    #endregion

    #region Şube dondurulduğunda iade engeli (REST-209 regresyonu)

    [Fact]
    public async Task Should_Reject_SupplierReturn_When_Branch_Is_Frozen()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var (_, goodsReceiptId, lineId, _) = await SeedGoodsReceiptAsync("FROZEN", orderedQuantity: 10, receivedQuantity: 10, unitPrice: 5);

            var branchOperationStateManager = GetRequiredService<BranchOperationStateManager>();
            await branchOperationStateManager.FreezeAsync(
                _currentOu.Id!.Value, BranchFreezeReason.StockCount, referenceId: null, Guid.NewGuid());

            var exception = await Assert.ThrowsAsync<BusinessException>(async () =>
            {
                await _supplierReturnAppService.CreateAsync(
                    NewReturn(goodsReceiptId, "SR-FROZEN-1", ReturnLine(lineId, 2)));
            });

            exception.Code.ShouldBe("Shared:BranchOperation:StockFrozen");
        });
    }

    #endregion
}
