using System;
using System.Linq;
using System.Security.Claims;
using System.Threading.Tasks;
using Restaurant.Inventory.Dtos.PurchaseOrderDtos;
using Restaurant.Inventory.Dtos.SupplierDtos;
using Restaurant.Inventory.Entities;
using Restaurant.Inventory.Services;
using Restaurant.Shared;
using Restaurant.Shared.Data;
using Restaurant.Shared.Organizations;
using Shouldly;
using Volo.Abp;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Identity;
using Volo.Abp.Security.Claims;
using Volo.Abp.Users;
using Xunit;

namespace Restaurant.Inventory.Tests.ApplicationServices;

public class PurchaseOrderAppService_Tests : InventoryIntegrationTestBase
{
    private readonly IPurchaseOrderAppService _purchaseOrderAppService;
    private readonly ISupplierAppService _supplierAppService;
    private readonly IRepository<IngredientDefinition, Guid> _definitionRepository;
    private readonly IRepository<OrganizationUnit, Guid> _organizationUnitRepository;
    private readonly ICurrentOrganizationUnit _currentOu;
    private readonly ICurrentPrincipalAccessor _currentPrincipalAccessor;

    private static int _identitySequence;
    private static int _nextOuCode = 1;

    public PurchaseOrderAppService_Tests()
    {
        _purchaseOrderAppService = GetRequiredService<IPurchaseOrderAppService>();
        _supplierAppService = GetRequiredService<ISupplierAppService>();
        _definitionRepository = GetRequiredService<IRepository<IngredientDefinition, Guid>>();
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

    private async Task<IngredientDefinition> CreateDefinitionAsync(string name, string code)
    {
        var definition = new IngredientDefinition(Guid.NewGuid(), name, code, UnitOfMeasure.Kilogram);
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

    private AddPurchaseOrderLineDto NewLine(Guid definitionId, decimal quantity, decimal unitPrice, decimal taxRate)
    {
        return new AddPurchaseOrderLineDto
        {
            IngredientDefinitionId = definitionId,
            Quantity = quantity,
            PurchaseUnitCode = "kg",
            UnitPrice = unitPrice,
            TaxRate = taxRate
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
        return (30000000000L + sequence).ToString();
    }

    #endregion

    #region Create

    [Fact]
    public async Task Should_Create_PurchaseOrder_In_Draft_Status()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var supplierId = await CreateSupplierAsync("Acme Foods", "SUP-PO-ACME");

            var order = await CreateDraftOrderAsync(supplierId);

            order.ShouldNotBeNull();
            order.Id.ShouldNotBe(Guid.Empty);
            order.Status.ShouldBe(1); // Draft
            order.SupplierTitle.ShouldBe("Acme Foods");
            order.OrderNumber.ShouldNotBeNullOrWhiteSpace();
            order.OrderNumber.ShouldStartWith("PO-");
            order.TotalNetAmount.ShouldBe(0);
            order.TotalTaxAmount.ShouldBe(0);
            order.Lines.ShouldBeEmpty();
        });
    }

    #endregion

    #region Lines & amount calculation

    [Fact]
    public async Task Should_Calculate_Line_And_Order_Totals_Correctly()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var supplierId = await CreateSupplierAsync("Amount Supplier", "SUP-PO-AMOUNT");
            var definition = await CreateDefinitionAsync("Un", "ING-PO-FLOUR");
            var order = await CreateDraftOrderAsync(supplierId);

            var updated = await _purchaseOrderAppService.AddLineAsync(order.Id, NewLine(definition.Id, 3, 10, 10));

            var line = updated.Lines.Single();
            line.LineNetAmount.ShouldBe(30.00m);
            line.LineTaxAmount.ShouldBe(3.00m);
            line.LineTotalAmount.ShouldBe(33.00m);

            updated.TotalNetAmount.ShouldBe(30.00m);
            updated.TotalTaxAmount.ShouldBe(3.00m);
            updated.TotalAmount.ShouldBe(33.00m);
        });
    }

    [Fact]
    public async Task Should_Sum_PerLine_Rounded_Amounts_Not_Round_After_Summing()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var supplierId = await CreateSupplierAsync("Rounding Supplier", "SUP-PO-ROUND");
            var definition = await CreateDefinitionAsync("Yağ", "ING-PO-OIL");
            var order = await CreateDraftOrderAsync(supplierId);

            // 3 * 10.005 = 30.015 -> yuvarlanınca 30.02 (AwayFromZero)
            var afterFirst = await _purchaseOrderAppService.AddLineAsync(order.Id, NewLine(definition.Id, 3, 10.005m, 0));
            afterFirst.Lines.Single().LineNetAmount.ShouldBe(30.02m);

            // İkinci satır: 1 * 10.005 = 10.005 -> 10.01
            var afterSecond = await _purchaseOrderAppService.AddLineAsync(order.Id, NewLine(definition.Id, 1, 10.005m, 0));

            // Toplam, satır bazında yuvarlanmış değerlerin toplamı olmalı: 30.02 + 10.01 = 40.03
            // (ham toplamı yuvarlamak 3*10.005 + 1*10.005 = 40.02 verirdi; kural satır bazında yuvarlamaktır).
            afterSecond.TotalNetAmount.ShouldBe(40.03m);
        });
    }

    [Fact]
    public async Task Should_Throw_When_PurchaseUnit_Is_Not_Supported_By_Ingredient()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var supplierId = await CreateSupplierAsync("Bad Unit Supplier", "SUP-PO-BADUNIT");
            var definition = await CreateDefinitionAsync("Şeker", "ING-PO-SUGAR");
            var order = await CreateDraftOrderAsync(supplierId);

            var input = NewLine(definition.Id, 1, 10, 0);
            input.PurchaseUnitCode = "lt"; // definition sadece kg destekliyor

            var exception = await Assert.ThrowsAsync<BusinessException>(async () =>
            {
                await _purchaseOrderAppService.AddLineAsync(order.Id, input);
            });

            exception.Code.ShouldBe("Inventory:InvalidPurchaseUnitForIngredient");
        });
    }

    [Fact]
    public async Task Should_Remove_Line_And_Recalculate_Totals()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var supplierId = await CreateSupplierAsync("Remove Line Supplier", "SUP-PO-REMOVE");
            var definition = await CreateDefinitionAsync("Tuz", "ING-PO-SALT");
            var order = await CreateDraftOrderAsync(supplierId);

            var updated = await _purchaseOrderAppService.AddLineAsync(order.Id, NewLine(definition.Id, 2, 5, 0));
            var lineId = updated.Lines.Single().Id;

            var afterRemove = await _purchaseOrderAppService.RemoveLineAsync(order.Id, lineId);

            afterRemove.Lines.ShouldBeEmpty();
            afterRemove.TotalNetAmount.ShouldBe(0);
        });
    }

    #endregion

    #region Status flow

    [Fact]
    public async Task Should_Throw_When_Submitting_Order_Without_Lines()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var supplierId = await CreateSupplierAsync("Empty Order Supplier", "SUP-PO-EMPTY");
            var order = await CreateDraftOrderAsync(supplierId);

            var exception = await Assert.ThrowsAsync<BusinessException>(async () =>
            {
                await _purchaseOrderAppService.SubmitForApprovalAsync(order.Id);
            });

            exception.Code.ShouldBe("Inventory:PurchaseOrderMustHaveAtLeastOneLine");
        });
    }

    [Fact]
    public async Task Should_Flow_Through_Full_Lifecycle_And_Record_Approval_Audit_Info()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var supplierId = await CreateSupplierAsync("Lifecycle Supplier", "SUP-PO-LIFECYCLE");
            var definition = await CreateDefinitionAsync("Domates", "ING-PO-TOMATO");
            var order = await CreateDraftOrderAsync(supplierId);

            await _purchaseOrderAppService.AddLineAsync(order.Id, NewLine(definition.Id, 1, 10, 0));

            var pending = await _purchaseOrderAppService.SubmitForApprovalAsync(order.Id);
            pending.Status.ShouldBe(2); // PendingApproval

            var approverId = Guid.NewGuid();
            PurchaseOrderDto approved;
            using (SetCurrentUser(approverId))
            {
                approved = await _purchaseOrderAppService.ApproveAsync(order.Id);
            }
            approved.Status.ShouldBe(3); // Approved
            approved.ApprovedByUserId.ShouldBe(approverId);
            approved.ApprovedAt.ShouldNotBeNull();

            var sent = await _purchaseOrderAppService.MarkAsSentAsync(order.Id);
            sent.Status.ShouldBe(4); // Sent

            var closed = await _purchaseOrderAppService.CloseAsync(order.Id);
            closed.Status.ShouldBe(5); // Closed
        });
    }

    [Fact]
    public async Task Should_Keep_Approval_Audit_Info_When_Reverted_To_Draft()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var supplierId = await CreateSupplierAsync("Revert Supplier", "SUP-PO-REVERT");
            var definition = await CreateDefinitionAsync("Biber", "ING-PO-PEPPER");
            var order = await CreateDraftOrderAsync(supplierId);
            await _purchaseOrderAppService.AddLineAsync(order.Id, NewLine(definition.Id, 1, 10, 0));
            await _purchaseOrderAppService.SubmitForApprovalAsync(order.Id);

            var approverId = Guid.NewGuid();
            using (SetCurrentUser(approverId))
            {
                await _purchaseOrderAppService.ApproveAsync(order.Id);
            }

            var reverted = await _purchaseOrderAppService.RevertToDraftAsync(order.Id);

            reverted.Status.ShouldBe(1); // Draft
            reverted.ApprovedByUserId.ShouldBe(approverId); // Audit izi korunur
            reverted.ApprovedAt.ShouldNotBeNull();
        });
    }

    [Fact]
    public async Task Should_Throw_When_Modifying_Lines_After_Approval()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var supplierId = await CreateSupplierAsync("Locked Supplier", "SUP-PO-LOCKED");
            var definition = await CreateDefinitionAsync("Patates", "ING-PO-POTATO");
            var order = await CreateDraftOrderAsync(supplierId);
            await _purchaseOrderAppService.AddLineAsync(order.Id, NewLine(definition.Id, 1, 10, 0));
            await _purchaseOrderAppService.SubmitForApprovalAsync(order.Id);

            using (SetCurrentUser(Guid.NewGuid()))
            {
                await _purchaseOrderAppService.ApproveAsync(order.Id);
            }

            var exception = await Assert.ThrowsAsync<BusinessException>(async () =>
            {
                await _purchaseOrderAppService.AddLineAsync(order.Id, NewLine(definition.Id, 1, 5, 0));
            });

            exception.Code.ShouldBe("Inventory:PurchaseOrderNotEditableInCurrentStatus");
        });
    }

    [Fact]
    public async Task Should_Throw_On_Invalid_Status_Transition()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var supplierId = await CreateSupplierAsync("Invalid Transition Supplier", "SUP-PO-INVALID");
            var order = await CreateDraftOrderAsync(supplierId);

            // Draft -> Sent doğrudan geçersiz (bkz. PurchaseOrder.AllowedTransitions)
            var exception = await Assert.ThrowsAsync<BusinessException>(async () =>
            {
                await _purchaseOrderAppService.MarkAsSentAsync(order.Id);
            });

            exception.Code.ShouldBe("Inventory:InvalidPurchaseOrderStatusTransition");
        });
    }

    [Fact]
    public async Task Should_Cancel_From_Draft_Status()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var supplierId = await CreateSupplierAsync("Cancel Supplier", "SUP-PO-CANCEL");
            var order = await CreateDraftOrderAsync(supplierId);

            var cancelled = await _purchaseOrderAppService.CancelAsync(order.Id);

            cancelled.Status.ShouldBe(6); // Cancelled
        });
    }

    [Fact]
    public async Task Should_Delete_Draft_Order_But_Not_Submitted_Order()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var supplierId = await CreateSupplierAsync("Delete Supplier", "SUP-PO-DELETE");
            var definition = await CreateDefinitionAsync("Havuç", "ING-PO-CARROT");

            var draftOrder = await CreateDraftOrderAsync(supplierId);
            await _purchaseOrderAppService.DeleteAsync(draftOrder.Id);

            var submittedOrder = await CreateDraftOrderAsync(supplierId);
            await _purchaseOrderAppService.AddLineAsync(submittedOrder.Id, NewLine(definition.Id, 1, 10, 0));
            await _purchaseOrderAppService.SubmitForApprovalAsync(submittedOrder.Id);

            var exception = await Assert.ThrowsAsync<BusinessException>(async () =>
            {
                await _purchaseOrderAppService.DeleteAsync(submittedOrder.Id);
            });

            exception.Code.ShouldBe("Inventory:PurchaseOrderNotEditableInCurrentStatus");
        });
    }

    #endregion

    #region Şube otoritesi

    // Gönderilmiş siparişin yazarı şubedir: kutulu şubede buluttan doğrudan kapatma ve iptal
    // reddedilir, gönderim öncesi işlemler ve kutusuz şube değişmez.

    // Tanım başına tek çağrı: UnitOfMeasure.Kilogram paylaşılan bir owned örnek, aynı iş biriminde
    // ikinci tanıma verilemez.
    private async Task<(Guid SupplierId, Guid DefinitionId)> CreateOrderReferencesAsync(string code)
    {
        var supplierId = await CreateSupplierAsync($"Supplier {code}", $"SUP-{code}");
        var definition = await CreateDefinitionAsync($"Ingredient {code}", $"ING-{code}");
        return (supplierId, definition.Id);
    }

    private async Task<PurchaseOrderDto> CreateApprovedOrderAsync(string code)
    {
        var (supplierId, definitionId) = await CreateOrderReferencesAsync(code);
        return await CreateApprovedOrderAsync(supplierId, definitionId);
    }

    private async Task<PurchaseOrderDto> CreateApprovedOrderAsync(Guid supplierId, Guid definitionId)
    {
        var order = await CreateDraftOrderAsync(supplierId);

        await _purchaseOrderAppService.AddLineAsync(order.Id, NewLine(definitionId, 2, 10, 0));
        await _purchaseOrderAppService.SubmitForApprovalAsync(order.Id);

        using (SetCurrentUser(Guid.NewGuid()))
        {
            return await _purchaseOrderAppService.ApproveAsync(order.Id);
        }
    }

    private async Task<PurchaseOrderDto> CreateSentOrderAsync(string code)
    {
        var approved = await CreateApprovedOrderAsync(code);
        return await _purchaseOrderAppService.MarkAsSentAsync(approved.Id);
    }

    private Task AssignBoxAuthorityAsync() =>
        GetRequiredService<BranchOperationStateManager>()
            .AssignBranchAuthorityAsync(_currentOu.Id!.Value, Guid.NewGuid());

    [Fact]
    public async Task Close_Of_Sent_Order_Should_Be_Rejected_When_Branch_Has_Active_Box()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var sent = await CreateSentOrderAsync("PO-BOX-CLOSE");
            await AssignBoxAuthorityAsync();

            var exception = await Should.ThrowAsync<BusinessException>(
                () => _purchaseOrderAppService.CloseAsync(sent.Id));

            exception.Code.ShouldBe(SharedErrorCodes.BranchAuthorityHeldByBox);
            (await _purchaseOrderAppService.GetAsync(sent.Id)).Status.ShouldBe((int)PurchaseOrderStatus.Sent);
        });
    }

    [Fact]
    public async Task Cancel_Of_Sent_Order_Should_Be_Rejected_When_Branch_Has_Active_Box()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var sent = await CreateSentOrderAsync("PO-BOX-CANCEL");
            await AssignBoxAuthorityAsync();

            var exception = await Should.ThrowAsync<BusinessException>(
                () => _purchaseOrderAppService.CancelAsync(sent.Id));

            exception.Code.ShouldBe(SharedErrorCodes.BranchAuthorityHeldByBox);
            (await _purchaseOrderAppService.GetAsync(sent.Id)).Status.ShouldBe((int)PurchaseOrderStatus.Sent);
        });
    }

    [Fact]
    public async Task Cancel_Of_Approved_Order_Should_Succeed_When_Branch_Has_Active_Box()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var approved = await CreateApprovedOrderAsync("PO-BOX-APPROVED");
            await AssignBoxAuthorityAsync();

            var cancelled = await _purchaseOrderAppService.CancelAsync(approved.Id);

            cancelled.Status.ShouldBe((int)PurchaseOrderStatus.Cancelled);
        });
    }

    [Fact]
    public async Task Close_And_Cancel_Of_Sent_Order_Should_Succeed_Without_Box()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var (supplierId, definitionId) = await CreateOrderReferencesAsync("PO-NOBOX");
            var toClose = await _purchaseOrderAppService.MarkAsSentAsync(
                (await CreateApprovedOrderAsync(supplierId, definitionId)).Id);
            var toCancel = await _purchaseOrderAppService.MarkAsSentAsync(
                (await CreateApprovedOrderAsync(supplierId, definitionId)).Id);

            (await _purchaseOrderAppService.CloseAsync(toClose.Id)).Status
                .ShouldBe((int)PurchaseOrderStatus.Closed);
            (await _purchaseOrderAppService.CancelAsync(toCancel.Id)).Status
                .ShouldBe((int)PurchaseOrderStatus.Cancelled);
        });
    }

    #endregion
}
