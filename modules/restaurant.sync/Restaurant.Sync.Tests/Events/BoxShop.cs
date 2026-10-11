using Restaurant.Shared.Sync;
using System;
using System.Security.Claims;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Restaurant.Devices.Entities;
using Restaurant.Devices.Services;
using Restaurant.Inventory.Entities;
using Restaurant.Order.Dtos;
using Restaurant.Order.Services;
using Restaurant.Products.Entities;
using Restaurant.Products.Enums;
using Restaurant.Shared.Authority;
using Restaurant.Shared.Data;
using Restaurant.Shared.Entities;
using Restaurant.Shared.Organizations;
using Restaurant.Inventory;
using Volo.Abp.Data;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Identity;
using Volo.Abp.MultiTenancy;
using Volo.Abp.Security.Claims;
using Volo.Abp.Uow;

namespace Restaurant.Sync.Tests.Events;

/// <summary>
/// Kutudaki bir şube: açık iş günü (isteğe bağlı), stoğa doğrudan bağlı ürün, isteğe bağlı menü ve
/// satış terminali. İşlemler gerçek uygulama servisleriyle ve kutunun istek bağlamıyla çalışır; test
/// host'u kutunun komut ve olay yakalayıcılarını yükler.
/// </summary>
public sealed class BoxShop
{
    private readonly IServiceProvider _services;

    private BoxShop(IServiceProvider services) => _services = services;

    public Guid? TenantId { get; private init; }
    public Guid BranchId { get; private init; }
    public Guid UserId { get; private init; }
    public Guid TerminalId { get; private set; }
    public Guid DefinitionId { get; private set; }
    public Guid VariantId { get; private set; }
    public Guid CardId { get; private set; }
    public Guid? SecondCardId { get; private set; }
    public Guid? MenuVariantId { get; private set; }

    /// <summary>
    /// Şube, kullanıcı ve kutu verilirse onlar kullanılır (bulut alımı testinde kutunun kimliği gerekir);
    /// verilmezse yenileri açılır.
    /// </summary>
    public static async Task<BoxShop> ArrangeAsync(
        IServiceProvider services,
        bool withMenu = false,
        decimal stock = 10m,
        bool withOpenDay = true,
        Guid? tenantId = null,
        Guid? branchId = null,
        Guid? userId = null,
        Guid? boxId = null)
    {
        var shop = new BoxShop(services)
        {
            TenantId = tenantId,
            BranchId = branchId ?? Guid.NewGuid(),
            UserId = userId ?? Guid.NewGuid()
        };
        var now = DateTime.Now;
        var suffix = Guid.NewGuid().ToString("N")[..8];

        await shop.UowAsync(async () =>
        {
            if (branchId == null)
            {
                await shop.Get<OrganizationUnitManager>().CreateAsync(
                    new OrganizationUnit(shop.BranchId, $"Kutu şubesi {shop.BranchId:N}", tenantId: tenantId));
            }

            if (userId == null)
            {
                var user = new IdentityUser(shop.UserId, $"box-{shop.UserId:N}", $"{shop.UserId:N}@test.local", tenantId);
                user.AddOrganizationUnit(shop.BranchId);
                await shop.Get<IRepository<IdentityUser, Guid>>().InsertAsync(user, autoSave: true);
            }

            if (withOpenDay)
            {
                // Hazır açık gün başlangıç paketiyle gelmiş sayılır; kutunun kendi işlemi değildir, olay üretmez.
                using var import = BootstrapImportScope.Begin();
                await shop.Get<IRepository<BusinessDay, Guid>>().InsertAsync(
                    new BusinessDay(Guid.NewGuid(), shop.BranchId, DateOnly.FromDateTime(now), now.AddHours(-1), shop.UserId)
                        { CreationTime = now.AddHours(-1) }, autoSave: true);
            }

            var category = new ProductCategory(Guid.NewGuid(), $"Kategori {suffix}", $"CAT-{suffix}");
            category.SetTaxRate(0);
            await shop.Get<IRepository<ProductCategory, Guid>>().InsertAsync(category, autoSave: true);
            (shop.DefinitionId, shop.VariantId, shop.CardId) =
                await shop.CreateDirectStockProductAsync(category.Id, $"Pepsi {suffix}", 2m, stock, availableForSale: true);

            if (withMenu)
            {
                var (_, friesVariantId, friesCardId) =
                    await shop.CreateDirectStockProductAsync(category.Id, $"Patates {suffix}", 0.5m, 10m, availableForSale: false);
                shop.SecondCardId = friesCardId;
                var menu = new Product(Guid.NewGuid(), $"Menü {suffix}", $"MNU-{suffix}", category.Id);
                menu.SetTaxRate(0);
                await shop.Get<IRepository<Product, Guid>>().InsertAsync(menu, autoSave: true);
                var menuVariant = new ProductVariant(Guid.NewGuid(), menu.Id, null, $"MV-{suffix}", 60m, "adet", "TRY", true);
                menuVariant.SetStockMode(ProductStockMode.Composite, null, null, null);
                await shop.Get<IRepository<ProductVariant, Guid>>().InsertAsync(menuVariant, autoSave: true);
                var components = shop.Get<IRepository<ProductComponent, Guid>>();
                await components.InsertAsync(new ProductComponent(Guid.NewGuid(), menuVariant.Id, shop.VariantId, 1m), autoSave: true);
                await components.InsertAsync(new ProductComponent(Guid.NewGuid(), menuVariant.Id, friesVariantId, 1m), autoSave: true);
                var availability = new ProductOrganizationUnit(Guid.NewGuid(), menuVariant.Id, shop.BranchId);
                availability.Enable();
                await shop.Get<IRepository<ProductOrganizationUnit, Guid>>().InsertAsync(availability, autoSave: true);
                shop.MenuVariantId = menuVariant.Id;
            }

            var box = boxId ?? (await shop.Get<BranchBoxManager>().CreateAsync(shop.BranchId, $"Kutu {suffix}")).Id;
            var terminal = new HardwareTerminal(Guid.NewGuid(), shop.BranchId, box, $"Terminal {suffix}");
            await shop.Get<IRepository<HardwareTerminal, Guid>>().InsertAsync(terminal, autoSave: true);
            shop.TerminalId = terminal.Id;
        });

        return shop;
    }

    /// <summary>Kutunun tek bir isteği: şube sabit, yazma otoritesi şube, aktör ve terminal oturumdan.</summary>
    public async Task RunAsync(Func<Task> action)
    {
        var current = Get<ICurrentOrganizationUnit>();
        var previous = current.Id;
        current.Change(BranchId);
        try
        {
            await UowAsync(async () =>
            {
                using var authority = Get<IWriteAuthorityContext>().Change(WriteAuthority.Branch(BranchId));
                using var actor = Get<ICurrentPrincipalAccessor>().Change(new ClaimsPrincipal(
                    new ClaimsIdentity(new[] { new Claim(AbpClaimTypes.UserId, UserId.ToString()) }, "box-pin")));
                using var terminal = Get<ICurrentTerminal>().Change(TerminalId, null);
                await action();
            });
        }
        finally
        {
            current.Change(previous);
        }
    }

    /// <summary>Kiracı bağlamında, transaction'lı bir iş birimi.</summary>
    public async Task UowAsync(Func<Task> action)
    {
        using var tenant = Get<ICurrentTenant>().Change(TenantId);
        using var uow = Get<IUnitOfWorkManager>().Begin(requiresNew: true, isTransactional: true);
        await action();
        await uow.CompleteAsync();
    }

    /// <summary>Kiracı bağlamında, şube filtresi kapalı okuma.</summary>
    public async Task<T> ReadAsync<T>(Func<Task<T>> read)
    {
        T result = default!;
        using (Get<IDataFilter>().Disable<IMultiOrganizationUnit>())
        {
            await UowAsync(async () => result = await read());
        }

        return result;
    }

    public async Task<OrderDto> OpenWithLineAsync(Guid? variantId = null, decimal quantity = 1m)
    {
        var orders = Get<IOrderAppService>();
        OrderDto order = null!;
        await RunAsync(async () => order = await orders.CreateAsync(new CreateOrderDto { ServiceType = 2, SalesChannel = 1 }));
        await RunAsync(async () => order = await orders.AddLineAsync(order.Id,
            new AddOrderLineDto { ProductVariantId = variantId ?? VariantId, Quantity = quantity }));
        return order;
    }

    public T Get<T>() where T : notnull => _services.GetRequiredService<T>();

    private async Task<(Guid DefinitionId, Guid VariantId, Guid CardId)> CreateDirectStockProductAsync(
        Guid categoryId, string name, decimal quantityPerUnit, decimal stock, bool availableForSale)
    {
        var code = Guid.NewGuid().ToString("N")[..8];
        var definition = new IngredientDefinition(Guid.NewGuid(), name, $"ING-{code}", new UnitOfMeasure("kg", "Kilogram", UnitType.Weight));
        await Get<IRepository<IngredientDefinition, Guid>>().InsertAsync(definition, autoSave: true);
        var product = new Product(Guid.NewGuid(), name, $"PRD-{code}", categoryId);
        product.SetTaxRate(0);
        await Get<IRepository<Product, Guid>>().InsertAsync(product, autoSave: true);
        var variant = new ProductVariant(Guid.NewGuid(), product.Id, null, $"VAR-{code}", 25m, "adet", "TRY", true);
        variant.SetStockMode(ProductStockMode.DirectStockLink, definition.Id, quantityPerUnit, "kg");
        await Get<IRepository<ProductVariant, Guid>>().InsertAsync(variant, autoSave: true);
        if (availableForSale)
        {
            var availability = new ProductOrganizationUnit(Guid.NewGuid(), variant.Id, BranchId);
            availability.Enable();
            await Get<IRepository<ProductOrganizationUnit, Guid>>().InsertAsync(availability, autoSave: true);
        }

        var card = new Ingredient(IngredientStockCardId.Create(TenantId, definition.Id, BranchId), definition.Id, 10m)
            { OrganizationUnitId = BranchId };
        card.AdjustStock(stock, "Açılış stoğu");
        await Get<IRepository<Ingredient, Guid>>().InsertAsync(card, autoSave: true);
        return (definition.Id, variant.Id, card.Id);
    }
}
