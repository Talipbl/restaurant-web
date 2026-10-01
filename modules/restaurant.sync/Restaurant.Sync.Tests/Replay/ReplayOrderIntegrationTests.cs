using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Restaurant.Devices.Entities;
using Restaurant.Devices.Services;
using Restaurant.Inventory;
using Restaurant.Inventory.Entities;
using Restaurant.Order;
using Restaurant.Order.Dtos;
using Restaurant.Order.Entities;
using Restaurant.Products.Entities;
using Restaurant.Products.Enums;
using Restaurant.Shared.Data;
using Restaurant.Shared.Entities;
using Restaurant.Shared.Organizations;
using Restaurant.Sync.Dtos;
using Restaurant.Sync.Entities;
using Restaurant.Sync.Replay;
using Restaurant.Sync.Services;
using Shouldly;
using Volo.Abp.Data;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Identity;
using Volo.Abp.PermissionManagement;
using Volo.Abp.Uow;
using Xunit;

namespace Restaurant.Sync.Tests.Replay;

public class ReplayOrderIntegrationTests : SyncIntegrationTestBase
{
    [Fact]
    public async Task Sekiz_saatlik_satis_stogu_tam_bir_kez_dusurmeli_ve_fiziksel_komut_uretmemeli()
    {
        var openedAt = DateTime.UtcNow.AddHours(-8);
        var catalogVersion = openedAt.AddMinutes(-1);
        var catalogCreatedAt = catalogVersion.AddMinutes(-1);
        var branchId = Guid.NewGuid();
        var userId = Guid.NewGuid();
        var orderId = Guid.NewGuid();
        var sourceLineId = 71;
        Guid boxId = default;
        Guid terminalId = default;
        Guid categoryId = default;
        Guid productId = default;
        Guid definitionId = default;
        Guid variantId = default;
        Guid availabilityId = default;
        Guid ingredientId = default;
        string credential = string.Empty;

        await WithUow(async () =>
        {
            await GetRequiredService<OrganizationUnitManager>().CreateAsync(
                new OrganizationUnit(branchId, $"Replay satış şubesi {branchId:N}"));
            var user = new IdentityUser(userId, $"replay-order-{userId:N}", $"{userId:N}@test.local");
            user.AddOrganizationUnit(branchId);
            await GetRequiredService<IRepository<IdentityUser, Guid>>().InsertAsync(user, autoSave: true);
            foreach (var permission in new[]
                     {
                         OrderPermissions.Orders.Create,
                         OrderPermissions.Orders.AddLine,
                         OrderPermissions.Orders.DeliverDirectly
                     })
                await GetRequiredService<IRepository<PermissionGrant, Guid>>().InsertAsync(
                    new PermissionGrant(Guid.NewGuid(), permission, "U", userId.ToString()), autoSave: true);

            var day = new BusinessDay(Guid.NewGuid(), branchId, DateOnly.FromDateTime(openedAt),
                openedAt.AddHours(-1), userId) { CreationTime = openedAt.AddHours(-1) };
            await GetRequiredService<IRepository<BusinessDay, Guid>>().InsertAsync(day, autoSave: true);

            var suffix = Guid.NewGuid().ToString("N")[..8];
            var category = new ProductCategory(Guid.NewGuid(), $"Kategori {suffix}", $"CAT-{suffix}");
            category.SetTaxRate(0);
            category.CreationTime = catalogCreatedAt;
            await GetRequiredService<IRepository<ProductCategory, Guid>>().InsertAsync(category, autoSave: true);
            categoryId = category.Id;

            var product = new Product(Guid.NewGuid(), $"Ürün {suffix}", $"PRD-{suffix}", category.Id);
            product.SetTaxRate(0);
            product.CreationTime = catalogCreatedAt;
            await GetRequiredService<IRepository<Product, Guid>>().InsertAsync(product, autoSave: true);
            productId = product.Id;

            var definition = new IngredientDefinition(Guid.NewGuid(), $"Malzeme {suffix}", $"ING-{suffix}",
                new UnitOfMeasure("kg", "Kilogram", UnitType.Weight)) { CreationTime = catalogCreatedAt };
            await GetRequiredService<IRepository<IngredientDefinition, Guid>>().InsertAsync(definition, autoSave: true);
            definitionId = definition.Id;

            var variant = new ProductVariant(Guid.NewGuid(), product.Id, null, $"VAR-{suffix}", 25m,
                "adet", "TRY", true);
            variant.SetStockMode(ProductStockMode.DirectStockLink, definition.Id, 2m, "kg");
            variant.CreationTime = catalogCreatedAt;
            await GetRequiredService<IRepository<ProductVariant, Guid>>().InsertAsync(variant, autoSave: true);
            variantId = variant.Id;

            var availability = new ProductOrganizationUnit(Guid.NewGuid(), variant.Id, branchId)
                { CreationTime = catalogCreatedAt };
            availability.Enable();
            await GetRequiredService<IRepository<ProductOrganizationUnit, Guid>>().InsertAsync(availability, autoSave: true);
            availabilityId = availability.Id;

            var ingredient = new Ingredient(Guid.NewGuid(), definition.Id, 10m) { OrganizationUnitId = branchId };
            ingredient.AdjustStock(10m, "Replay başlangıç stoku");
            ingredient.CreationTime = catalogCreatedAt;
            await GetRequiredService<IRepository<Ingredient, Guid>>().InsertAsync(ingredient, autoSave: true);
            ingredientId = ingredient.Id;

            var box = await GetRequiredService<BranchBoxManager>().CreateAsync(branchId, $"Replay kutusu {suffix}");
            boxId = box.Id;
            var terminal = new HardwareTerminal(Guid.NewGuid(), branchId, box.Id, $"Replay terminali {suffix}");
            await GetRequiredService<IRepository<HardwareTerminal, Guid>>().InsertAsync(terminal, autoSave: true);
            terminalId = terminal.Id;
        });
        await WithUow(async () =>
        {
            await BackdateAsync<ProductCategory>(categoryId, catalogCreatedAt);
            await BackdateAsync<Product>(productId, catalogCreatedAt);
            await BackdateAsync<ProductVariant>(variantId, catalogCreatedAt);
            await BackdateAsync<ProductOrganizationUnit>(availabilityId, catalogCreatedAt);
            await BackdateAsync<IngredientDefinition>(definitionId, catalogCreatedAt);
        });
        await WithUnfilteredUow(async () =>
        {
            var token = await GetRequiredService<BranchBoxManager>().IssueEnrollmentTokenAsync(boxId);
            credential = (await GetRequiredService<BranchBoxManager>().EnrollAsync(boxId, token)).Credential;
        });

        var service = GetRequiredService<ISyncCommandAppService>();
        var orderNumber = $"OFF-{Guid.NewGuid():N}"[..20];
        var create = Request(1, "CreateOrder", orderId, boxId, credential, branchId, userId, terminalId,
            openedAt, catalogVersion, 0, new Dictionary<string, JsonElement>
            {
                ["input"] = JsonSerializer.SerializeToElement(new CreateOrderDto { ServiceType = 2, SalesChannel = 1 }, SyncReplayRegistry.JsonOptions)
            }, SourceOrder(orderId, orderNumber, branchId, openedAt, catalogVersion));
        var createResult = await service.SubmitAsync(create);
        createResult.Error.ShouldBeNull();
        createResult.Accepted.ShouldBeTrue();

        var line = new Dictionary<string, object?>
        {
            ["id"] = sourceLineId,
            ["productVariantId"] = variantId,
            ["quantity"] = 2m,
            ["unitPrice"] = 25m,
            ["taxRate"] = 0m,
            ["unitCost"] = null,
            ["discountAmount"] = 0m,
            ["status"] = 1,
            ["campaignId"] = null,
            ["selectedModifiers"] = Array.Empty<object>()
        };
        var add = Request(2, "AddLine", orderId, boxId, credential, branchId, userId, terminalId,
            openedAt.AddMinutes(1), catalogVersion, 1, new Dictionary<string, JsonElement>
            {
                ["id"] = JsonSerializer.SerializeToElement(orderId),
                ["input"] = JsonSerializer.SerializeToElement(new AddOrderLineDto
                {
                    ProductVariantId = variantId,
                    Quantity = 2m
                }, SyncReplayRegistry.JsonOptions)
            }, SourceOrder(orderId, orderNumber, branchId, openedAt, catalogVersion, 50m, line));
        var addResult = await service.SubmitAsync(add);
        addResult.Error.ShouldBeNull();
        addResult.Accepted.ShouldBeTrue();

        line["status"] = 4;
        var deliver = Request(3, "DeliverLinesDirectly", orderId, boxId, credential, branchId, userId, terminalId,
            openedAt.AddMinutes(2), catalogVersion, 2, new Dictionary<string, JsonElement>
            {
                ["id"] = JsonSerializer.SerializeToElement(orderId),
                ["input"] = JsonSerializer.SerializeToElement(new OrderLineIdsDto { LineIds = { sourceLineId } }, SyncReplayRegistry.JsonOptions)
            }, SourceOrder(orderId, orderNumber, branchId, openedAt, catalogVersion, 50m, line));
        var deliverResult = await service.SubmitAsync(deliver);
        deliverResult.Error.ShouldBeNull();
        deliverResult.Accepted.ShouldBeTrue();
        (await service.SubmitAsync(deliver)).IsDuplicate.ShouldBeTrue();

        await WithUow(async () =>
        {
            var ingredient = await GetRequiredService<IRepository<Ingredient, Guid>>().GetAsync(ingredientId);
            ingredient.CurrentStock.ShouldBe(6m);
            var transactions = await GetRequiredService<IRepository<StockTransaction, Guid>>()
                .GetListAsync(x => x.IngredientId == ingredientId);
            transactions.Count.ShouldBe(1);
            transactions.Single().Quantity.ShouldBe(-4m);
            (await GetRequiredService<IRepository<DeviceCommand, Guid>>().GetCountAsync()).ShouldBe(0);
            (await GetRequiredService<IRepository<SyncCommandInbox, Guid>>().GetCountAsync()).ShouldBe(3);
            var order = await GetRequiredService<IRepository<Restaurant.Order.Entities.Order, Guid>>().GetAsync(orderId);
            order.CreationTime.ShouldBe(openedAt);
            order.Lines.Single().FiredAt.ShouldBe(openedAt.AddMinutes(2));
        });
    }

    private static JsonElement SourceOrder(Guid id, string number, Guid branchId, DateTime createdAt,
        DateTime catalogVersion, decimal total = 0, params Dictionary<string, object?>[] lines)
        => JsonSerializer.SerializeToElement(new Dictionary<string, object?>
        {
            ["id"] = id,
            ["orderNumber"] = number,
            ["totalAmount"] = total,
            ["totalTaxAmount"] = 0m,
            ["status"] = 1,
            ["serviceType"] = 2,
            ["salesChannel"] = 1,
            ["tableId"] = null,
            ["organizationUnitId"] = branchId,
            ["ownerOrganizationUnitId"] = branchId,
            ["ownershipAcquiredAt"] = createdAt,
            ["ownershipVersion"] = 1L,
            ["catalogVersion"] = catalogVersion,
            ["creationTime"] = createdAt,
            ["lines"] = lines,
            ["payments"] = Array.Empty<object>()
        }, SyncReplayRegistry.JsonOptions);

    private static SubmitSyncCommandDto Request(long seq, string commandName, Guid aggregateId, Guid boxId,
        string credential, Guid branchId, Guid actorId, Guid terminalId, DateTime occurredAt, DateTime catalogVersion,
        long previousSeq, IReadOnlyDictionary<string, JsonElement> arguments, JsonElement source)
    {
        var expectedOwnershipVersion = commandName == "CreateOrder" ? 0 : 1;
        var payload = JsonSerializer.Serialize(new SyncInvocationPayload(arguments, source, previousSeq, expectedOwnershipVersion),
            SyncReplayRegistry.JsonOptions);
        return new SubmitSyncCommandDto
        {
            CommandId = Guid.NewGuid(),
            BoxId = boxId,
            Credential = credential,
            OrganizationUnitId = branchId,
            Seq = seq,
            AggregateType = "Order",
            AggregateId = aggregateId,
            CommandName = commandName,
            PayloadVersion = 2,
            PayloadJson = payload,
            PayloadHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(payload))),
            ActorUserId = actorId,
            TerminalId = terminalId,
            OccurredAt = occurredAt,
            CatalogVersion = catalogVersion
        };
    }

    private async Task WithUow(Func<Task> action)
    {
        using var uow = GetRequiredService<IUnitOfWorkManager>().Begin(requiresNew: true, isTransactional: true);
        await action();
        await uow.CompleteAsync();
    }

    private async Task WithUnfilteredUow(Func<Task> action)
    {
        using var disabled = GetRequiredService<IDataFilter>().Disable<IMultiOrganizationUnit>();
        await WithUow(action);
    }

    private async Task BackdateAsync<T>(Guid id, DateTime createdAt)
        where T : Volo.Abp.Domain.Entities.Auditing.FullAuditedAggregateRoot<Guid>
    {
        var query = await GetRequiredService<IRepository<T, Guid>>().GetQueryableAsync();
        await query.Where(x => x.Id == id).ExecuteUpdateAsync(update => update
            .SetProperty(x => x.CreationTime, createdAt)
            .SetProperty(x => x.LastModificationTime, (DateTime?)null));
    }
}
