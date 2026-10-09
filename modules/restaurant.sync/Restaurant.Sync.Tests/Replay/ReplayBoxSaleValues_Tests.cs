using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Restaurant.Devices.Entities;
using Restaurant.Devices.Services;
using Restaurant.Order;
using Restaurant.Order.Dtos;
using Restaurant.Order.Services;
using Restaurant.Products.Entities;
using Restaurant.Products.Enums;
using Restaurant.Products.Services;
using Restaurant.Shared.Authority;
using Restaurant.Shared.Data;
using Restaurant.Shared.Entities;
using Restaurant.Shared.Organizations;
using Restaurant.Sync.Dtos;
using Restaurant.Sync.Entities;
using Restaurant.Sync.Services;
using Shouldly;
using Volo.Abp;
using Volo.Abp.Data;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Guids;
using Volo.Abp.Identity;
using Volo.Abp.MultiTenancy;
using Volo.Abp.Security.Claims;
using Volo.Abp.Uow;
using Xunit;
using OrderEntity = Restaurant.Order.Entities.Order;

namespace Restaurant.Sync.Tests.Replay;

/// <summary>
/// Kutuda kesinti sırasında yapılmış satış, bulutta kendi güncel kataloğuyla yeniden fiyatlanmaz ve
/// yeniden doğrulanmaz: satırın fiyatı, KDV oranı, maliyeti, seçenekleri ve kampanya indirimi kutunun
/// kaynak sonucundan alınır. Satış kutudan sonra katalog bulutta değişir; replay yine uygulanmalıdır.
///
/// <para>
/// Kutu tarafı gerçek <c>SyncCommandInterceptor</c>'dan geçer; zarf outbox'a kaydedilen komuttur.
/// Kutu ile bulut aynı veritabanını paylaştığı için kutunun sipariş satırları replay'den önce silinir.
/// </para>
/// </summary>
public class ReplayBoxSaleValues_Tests : SyncIntegrationTestBase
{
    [Fact]
    public async Task Sipariste_olmayan_urunun_fiyati_degisirse_replay_uygulanmali()
    {
        var shop = await ArrangeAsync();
        var sale = await SellOnBoxAsync(shop);

        await ChangeVariantAsync(shop.OtherVariantId, v => v.SetPrice(99m));

        await ReplayShouldSucceedAsync(sale);
    }

    [Fact]
    public async Task Siparisteki_urunun_fiyati_degisirse_satir_kutunun_fiyatiyla_yazilmali()
    {
        var shop = await ArrangeAsync();
        var sale = await SellOnBoxAsync(shop);

        await ChangeVariantAsync(shop.VariantId, v => v.SetPrice(30m));

        await ReplayShouldSucceedAsync(sale);
        var order = await CloudOrderAsync(sale.OrderId);
        order.Lines.Single().UnitPrice.ShouldBe(25m);
        order.TotalAmount.ShouldBe(sale.BoxTotalAmount);
    }

    [Fact]
    public async Task Siparisteki_urunun_kdv_orani_degisirse_satir_kutunun_oraniyla_yazilmali()
    {
        var shop = await ArrangeAsync();
        var sale = await SellOnBoxAsync(shop);

        await WithUow(async () =>
        {
            var products = GetRequiredService<IRepository<Product, Guid>>();
            var product = await products.GetAsync(shop.ProductId);
            product.SetTaxRate(20m);
            await products.UpdateAsync(product, autoSave: true);
        });

        await ReplayShouldSucceedAsync(sale);
        (await CloudOrderAsync(sale.OrderId)).Lines.Single().TaxRate.ShouldBe(10m);
    }

    [Fact]
    public async Task Secenegin_sube_ek_ucreti_degisirse_secenek_kutunun_ucretiyle_yazilmali()
    {
        var shop = await ArrangeAsync();
        var sale = await SellOnBoxAsync(shop, withOption: true);

        await ChangeOptionBranchAsync(shop, x => x.SetExtraCharge(5m));

        await ReplayShouldSucceedAsync(sale);
        var line = (await CloudOrderAsync(sale.OrderId)).Lines.Single();
        line.SelectedModifiers.Single().ExtraCharge.ShouldBe(3m);
        line.SelectedModifiers.Single().ModifierOptionId.ShouldBe(shop.OptionId);
    }

    [Fact]
    public async Task Baska_subenin_maliyet_guncellemesi_replay_i_reddettirmemeli()
    {
        var shop = await ArrangeAsync();
        var sale = await SellOnBoxAsync(shop);
        var otherBranchId = Guid.NewGuid();
        await WithUow(() => GetRequiredService<OrganizationUnitManager>().CreateAsync(
            new OrganizationUnit(otherBranchId, $"Diğer şube {otherBranchId:N}")));

        // Başka şubedeki mal kabulün tetiklediği maliyet işinin yaptığı güncelleme.
        await UpdateCostAsync(shop.VariantId, otherBranchId, 7m);

        await ReplayShouldSucceedAsync(sale);
    }

    [Fact]
    public async Task Kuyrukta_siparisten_once_gelen_maliyet_guncellemesi_siparisi_reddettirmemeli()
    {
        var shop = await ArrangeAsync();
        var sale = await SellOnBoxAsync(shop);
        var service = GetRequiredService<ISyncCommandAppService>();

        (await service.SubmitAsync(sale.Create)).Accepted.ShouldBeTrue();
        // Kutunun kendi mal kabul replay'i bulutta maliyet işini tetikler; iş bu şubenin maliyetini günceller.
        await UpdateCostAsync(shop.VariantId, shop.BranchId, 9m);
        var addLine = await service.SubmitAsync(sale.AddLine);

        addLine.Error.ShouldBeNull();
        addLine.Accepted.ShouldBeTrue();
        (await CloudOrderAsync(sale.OrderId)).Lines.Single().UnitCost.ShouldBe(4m);
    }

    [Fact]
    public async Task Bulutta_maliyet_degisirse_satir_kutunun_maliyetiyle_yazilmali()
    {
        var shop = await ArrangeAsync();
        var sale = await SellOnBoxAsync(shop);

        await UpdateCostAsync(shop.VariantId, shop.BranchId, 9m);

        await ReplayShouldSucceedAsync(sale);
        (await CloudOrderAsync(sale.OrderId)).Lines.Single().UnitCost.ShouldBe(4m);
    }

    [Fact]
    public async Task Kutuda_maliyet_bossa_bulutta_da_bos_yazilmali()
    {
        var shop = await ArrangeAsync(withCost: false);
        var sale = await SellOnBoxAsync(shop);

        await UpdateCostAsync(shop.VariantId, shop.BranchId, 9m);

        await ReplayShouldSucceedAsync(sale);
        (await CloudOrderAsync(sale.OrderId)).Lines.Single().UnitCost.ShouldBeNull();
    }

    [Fact]
    public async Task Urun_menuden_cikarilirsa_replay_uygulanmali()
    {
        var shop = await ArrangeAsync(withMenu: true);
        var sale = await SellOnBoxAsync(shop);

        await WithUow(async () =>
        {
            var menus = GetRequiredService<IRepository<Menu, Guid>>();
            var menu = await menus.GetAsync(shop.MenuId!.Value);
            menu.Deactivate();
            await menus.UpdateAsync(menu, autoSave: true);
        });

        await ReplayShouldSucceedAsync(sale);
    }

    [Fact]
    public async Task Urun_subede_satisa_kapatilirsa_replay_uygulanmali()
    {
        var shop = await ArrangeAsync();
        var sale = await SellOnBoxAsync(shop);

        await WithUnfilteredUow(async () =>
        {
            var links = GetRequiredService<IRepository<ProductOrganizationUnit, Guid>>();
            var link = await links.FirstAsync(x => x.ProductVariantId == shop.VariantId && x.OrganizationUnitId == shop.BranchId);
            link.Disable();
            await links.UpdateAsync(link, autoSave: true);
        });

        await ReplayShouldSucceedAsync(sale);
    }

    [Fact]
    public async Task Secenek_subede_satisa_kapatilirsa_replay_uygulanmali()
    {
        var shop = await ArrangeAsync();
        var sale = await SellOnBoxAsync(shop, withOption: true);

        await ChangeOptionBranchAsync(shop, x => x.Disable());

        await ReplayShouldSucceedAsync(sale);
    }

    [Fact]
    public async Task Secenek_grubu_zorunlu_yapilirsa_replay_uygulanmali()
    {
        var shop = await ArrangeAsync();
        var sale = await SellOnBoxAsync(shop, withOption: false);

        await WithUow(async () =>
        {
            var groups = GetRequiredService<IRepository<ModifierGroup, Guid>>();
            var group = await groups.GetAsync(shop.GroupId);
            group.SetRequired(true);
            await groups.UpdateAsync(group, autoSave: true);
        });

        await ReplayShouldSucceedAsync(sale);
    }

    [Fact]
    public async Task Urun_varyanti_silinirse_replay_uygulanmali()
    {
        var shop = await ArrangeAsync();
        var sale = await SellOnBoxAsync(shop);

        await WithUow(() => GetRequiredService<IRepository<ProductVariant, Guid>>().DeleteAsync(shop.VariantId, autoSave: true));

        await ReplayShouldSucceedAsync(sale);
        (await CloudOrderAsync(sale.OrderId)).Lines.Single().UnitPrice.ShouldBe(25m);
    }

    [Fact]
    public async Task Secenek_silinirse_replay_uygulanmali()
    {
        var shop = await ArrangeAsync();
        var sale = await SellOnBoxAsync(shop, withOption: true);

        await WithUow(() => GetRequiredService<IRepository<ModifierOption, Guid>>().DeleteAsync(shop.OptionId, autoSave: true));

        await ReplayShouldSucceedAsync(sale);
        (await CloudOrderAsync(sale.OrderId)).Lines.Single().SelectedModifiers.Single().Name.ShouldBe("Ekstra peynir");
    }

    [Fact]
    public async Task Baska_kiracinin_varyanti_kalici_reddedilmeli()
    {
        var shop = await ArrangeAsync();
        var sale = await SellOnBoxAsync(shop);
        var foreignVariantId = Guid.NewGuid();
        using (GetRequiredService<ICurrentTenant>().Change(Guid.NewGuid()))
        {
            await WithUow(async () =>
            {
                var code = foreignVariantId.ToString("N")[..8];
                var category = new ProductCategory(Guid.NewGuid(), $"Yabancı {code}", $"YCT-{code}");
                await GetRequiredService<IRepository<ProductCategory, Guid>>().InsertAsync(category, autoSave: true);
                var product = new Product(Guid.NewGuid(), $"Yabancı {code}", $"YPR-{code}", category.Id);
                await GetRequiredService<IRepository<Product, Guid>>().InsertAsync(product, autoSave: true);
                await GetRequiredService<IRepository<ProductVariant, Guid>>().InsertAsync(
                    new ProductVariant(foreignVariantId, product.Id, null, $"YVR-{code}", 25m, "adet", "TRY", true), autoSave: true);
            });
        }

        await ShouldBeRejectedPermanentlyAsync(sale, foreignVariantId);
    }

    [Fact]
    public async Task Olmayan_varyant_kalici_reddedilmeli()
    {
        var shop = await ArrangeAsync();
        var sale = await SellOnBoxAsync(shop);

        await ShouldBeRejectedPermanentlyAsync(sale, Guid.NewGuid());
    }

    [Fact]
    public async Task Daha_once_katalog_korumasiyla_reddedilmis_komut_yeniden_denemede_uygulanmali()
    {
        var shop = await ArrangeAsync();
        var sale = await SellOnBoxAsync(shop);
        var service = GetRequiredService<ISyncCommandAppService>();
        (await service.SubmitAsync(sale.Create)).Accepted.ShouldBeTrue();

        // Değişiklikten önceki bulut bu komutu katalog korumasıyla kalıcı reddetmişti: gelen kutu satırı
        // ve senkron hata kaydı o kodla durur. Satır, aktörün şube yetkisi geçici olarak alınıp
        // gerçek zarfla üretilir, sonra hata kodu katalog korumasınınkine çevrilir.
        await SetActorBranchAsync(shop, assigned: false);
        (await service.SubmitAsync(sale.AddLine)).IsPermanentFailure.ShouldBeTrue();
        await WithUnfilteredUow(async () =>
        {
            var inbox = GetRequiredService<IRepository<SyncCommandInbox, Guid>>();
            var row = await inbox.FirstAsync(x => x.CommandId == sale.AddLine.CommandId);
            row.Fail(SyncErrorCodes.ReplayCatalogMismatch, DateTime.Now);
            await inbox.UpdateAsync(row, autoSave: true);
        });
        await SetActorBranchAsync(shop, assigned: true);

        var retried = await service.SubmitAsync(sale.AddLine);

        retried.Error.ShouldBeNull();
        retried.Accepted.ShouldBeTrue();
        await WithUnfilteredUow(async () =>
        {
            var row = await GetRequiredService<IRepository<SyncCommandInbox, Guid>>().FirstAsync(x => x.CommandId == sale.AddLine.CommandId);
            row.Applied.ShouldBeTrue();
            var exception = await GetRequiredService<IRepository<Entities.SyncException, Guid>>().FirstAsync(x => x.InboxId == row.Id);
            exception.Resolved.ShouldBeTrue();
        });
    }

    [Fact]
    public async Task Kampanya_sona_ererse_satir_kutunun_indirimiyle_yazilmali()
    {
        var shop = await ArrangeAsync();
        var campaignId = await CreateCampaignAsync(shop, 10m);
        var sale = await SellOnBoxAsync(shop);
        sale.BoxLine.GetProperty("discountAmount").GetDecimal().ShouldBe(5m);

        await ChangeCampaignAsync(campaignId, c => c.Deactivate());

        await ReplayShouldSucceedAsync(sale);
        var line = (await CloudOrderAsync(sale.OrderId)).Lines.Single();
        line.DiscountAmount.ShouldBe(5m);
        line.CampaignId.ShouldBe(campaignId);
    }

    [Fact]
    public async Task Yeni_kampanya_baslarsa_satira_bulutun_kampanyasi_uygulanmamali()
    {
        var shop = await ArrangeAsync();
        var sale = await SellOnBoxAsync(shop);

        await CreateCampaignAsync(shop, 10m);

        await ReplayShouldSucceedAsync(sale);
        var line = (await CloudOrderAsync(sale.OrderId)).Lines.Single();
        line.DiscountAmount.ShouldBe(0m);
        line.CampaignId.ShouldBeNull();
    }

    [Fact]
    public async Task Kampanya_orani_degisirse_satir_kutunun_indirimiyle_yazilmali()
    {
        var shop = await ArrangeAsync();
        var campaignId = await CreateCampaignAsync(shop, 10m);
        var sale = await SellOnBoxAsync(shop);

        await ChangeCampaignAsync(campaignId, c => c.SetDiscount(CampaignDiscountType.Percentage, 20m));

        await ReplayShouldSucceedAsync(sale);
        (await CloudOrderAsync(sale.OrderId)).Lines.Single().DiscountAmount.ShouldBe(5m);
    }

    private sealed record Shop(Guid BranchId, Guid UserId, Guid BoxId, string Credential, Guid TerminalId,
        Guid ProductId, Guid VariantId, Guid OtherVariantId, Guid GroupId, Guid OptionId, Guid? MenuId);

    private sealed record BoxSale(Guid OrderId, SubmitSyncCommandDto Create, SubmitSyncCommandDto AddLine,
        decimal BoxTotalAmount, JsonElement BoxLine);

    /// <summary>
    /// Şube, kullanıcı, açık iş günü; KDV'si %10, fiyatı 25, şube maliyeti 4 olan bir ürün; ek ücreti
    /// 3 olan bir seçenek; kutu ve terminal. Kutunun katalog sürümü kurulumdan sonraki andır.
    /// </summary>
    private async Task<Shop> ArrangeAsync(bool withCost = true, bool withMenu = false)
    {
        var now = DateTime.Now;
        var branchId = Guid.NewGuid();
        var userId = Guid.NewGuid();
        var suffix = Guid.NewGuid().ToString("N")[..8];
        Guid boxId = default, terminalId = default, productId = default, variantId = default, otherVariantId = default,
            groupId = default, optionId = default;
        Guid? menuId = null;
        string credential = string.Empty;

        await WithUow(async () =>
        {
            await GetRequiredService<OrganizationUnitManager>().CreateAsync(new OrganizationUnit(branchId, $"Satış şubesi {branchId:N}"));
            var user = new IdentityUser(userId, $"replay-sale-{userId:N}", $"{userId:N}@test.local");
            user.AddOrganizationUnit(branchId);
            await GetRequiredService<IRepository<IdentityUser, Guid>>().InsertAsync(user, autoSave: true);
            await GetRequiredService<IRepository<BusinessDay, Guid>>().InsertAsync(
                new BusinessDay(Guid.NewGuid(), branchId, DateOnly.FromDateTime(now), now.AddHours(-1), userId)
                    { CreationTime = now.AddHours(-1) }, autoSave: true);

            var category = new ProductCategory(Guid.NewGuid(), $"Kategori {suffix}", $"CAT-{suffix}");
            category.SetTaxRate(0);
            await GetRequiredService<IRepository<ProductCategory, Guid>>().InsertAsync(category, autoSave: true);

            (productId, variantId) = await CreateProductAsync(branchId, category.Id, $"Tost {suffix}", 10m, withCost);
            (_, otherVariantId) = await CreateProductAsync(branchId, category.Id, $"Çay {suffix}", 10m, withCost);

            var group = new ModifierGroup(Guid.NewGuid(), $"Ekler {suffix}", $"GRP-{suffix}", false, ModifierSelectionType.Multi);
            await GetRequiredService<IRepository<ModifierGroup, Guid>>().InsertAsync(group, autoSave: true);
            groupId = group.Id;
            await GetRequiredService<IRepository<ProductModifierGroupAssignment, Guid>>().InsertAsync(
                new ProductModifierGroupAssignment(Guid.NewGuid(), productId, group.Id), autoSave: true);
            var option = new ModifierOption(Guid.NewGuid(), group.Id, "Ekstra peynir");
            await GetRequiredService<IRepository<ModifierOption, Guid>>().InsertAsync(option, autoSave: true);
            optionId = option.Id;
            var optionBranch = new ModifierOptionOrganizationUnit(Guid.NewGuid(), option.Id, branchId);
            optionBranch.Enable();
            optionBranch.SetExtraCharge(3m);
            await GetRequiredService<IRepository<ModifierOptionOrganizationUnit, Guid>>().InsertAsync(optionBranch, autoSave: true);

            if (withMenu)
            {
                var menu = new Menu(Guid.NewGuid(), $"Menü {suffix}", $"MNU-{suffix}");
                await GetRequiredService<IRepository<Menu, Guid>>().InsertAsync(menu, autoSave: true);
                await GetRequiredService<IRepository<MenuItem, Guid>>().InsertAsync(
                    new MenuItem(Guid.NewGuid(), menu.Id, variantId), autoSave: true);
                menuId = menu.Id;
            }

            var box = await GetRequiredService<BranchBoxManager>().CreateAsync(branchId, $"Satış kutusu {suffix}");
            boxId = box.Id;
            var terminal = new HardwareTerminal(Guid.NewGuid(), branchId, box.Id, $"Satış terminali {suffix}");
            await GetRequiredService<IRepository<HardwareTerminal, Guid>>().InsertAsync(terminal, autoSave: true);
            terminalId = terminal.Id;
        });
        await WithUnfilteredUow(async () =>
        {
            var token = await GetRequiredService<BranchBoxManager>().IssueEnrollmentTokenAsync(boxId);
            credential = (await GetRequiredService<BranchBoxManager>().EnrollAsync(boxId, token)).Credential;

            // Kutunun katalog sürümü sağlayıcısı yapılandırmadaki şubeye bakar (SyncTestData.BranchId).
            var state = new CatalogSyncState(Guid.NewGuid(), SyncTestData.BranchId);
            state.RecordSuccess(DateTime.Now, DateTime.Now);
            await GetRequiredService<IRepository<CatalogSyncState, Guid>>().InsertAsync(state, autoSave: true);
        });

        return new Shop(branchId, userId, boxId, credential, terminalId, productId, variantId, otherVariantId,
            groupId, optionId, menuId);
    }

    private async Task<(Guid ProductId, Guid VariantId)> CreateProductAsync(Guid branchId, Guid categoryId, string name,
        decimal taxRate, bool withCost)
    {
        var code = Guid.NewGuid().ToString("N")[..8];
        var product = new Product(Guid.NewGuid(), name, $"PRD-{code}", categoryId);
        product.SetTaxRate(taxRate);
        await GetRequiredService<IRepository<Product, Guid>>().InsertAsync(product, autoSave: true);
        var variant = new ProductVariant(Guid.NewGuid(), product.Id, null, $"VAR-{code}", 25m, "adet", "TRY", true);
        await GetRequiredService<IRepository<ProductVariant, Guid>>().InsertAsync(variant, autoSave: true);
        var link = new ProductOrganizationUnit(Guid.NewGuid(), variant.Id, branchId);
        link.Enable();
        if (withCost) link.UpdateCost(4m, "TRY", Guid.NewGuid(), 1);
        await GetRequiredService<IRepository<ProductOrganizationUnit, Guid>>().InsertAsync(link, autoSave: true);
        return (product.Id, variant.Id);
    }

    /// <summary>Kutuda sipariş açılır ve 2 adet satır eklenir; kutunun sipariş satırları sonra silinir.</summary>
    private async Task<BoxSale> SellOnBoxAsync(Shop shop, bool withOption = false)
    {
        var orders = GetRequiredService<IOrderAppService>();
        OrderDto order = null!;
        var create = await OnBoxAsync(shop, async () => order = await orders.CreateAsync(new CreateOrderDto { ServiceType = 2, SalesChannel = 1 }));
        var input = new AddOrderLineDto { ProductVariantId = shop.VariantId, Quantity = 2m };
        if (withOption) input.SelectedModifierOptionIds.Add(shop.OptionId);
        var addLine = await OnBoxAsync(shop, async () => order = await orders.AddLineAsync(order.Id, input));

        await WithUnfilteredUow(async () =>
        {
            using var softDelete = GetRequiredService<IDataFilter>().Disable<ISoftDelete>();
            var repository = GetRequiredService<IRepository<OrderEntity, Guid>>();
            await repository.HardDeleteAsync(await repository.GetAsync(order.Id, includeDetails: true), autoSave: true);
        });

        var source = JsonDocument.Parse(addLine.PayloadJson).RootElement.GetProperty("sourceResult");
        return new BoxSale(order.Id, create, addLine, source.GetProperty("totalAmount").GetDecimal(),
            source.GetProperty("lines")[0].Clone());
    }

    private async Task ReplayShouldSucceedAsync(BoxSale sale)
    {
        var service = GetRequiredService<ISyncCommandAppService>();
        foreach (var command in new[] { sale.Create, sale.AddLine })
        {
            var result = await service.SubmitAsync(command);
            result.Error.ShouldBeNull($"{command.CommandName} reddedildi");
            result.Accepted.ShouldBeTrue();
        }
    }

    /// <summary>Kutunun zarfında satırın varyantı (komut argümanı ve kaynak sonuç) değiştirilir.</summary>
    private async Task ShouldBeRejectedPermanentlyAsync(BoxSale sale, Guid variantId)
    {
        var service = GetRequiredService<ISyncCommandAppService>();
        (await service.SubmitAsync(sale.Create)).Accepted.ShouldBeTrue();
        var payload = JsonNode.Parse(sale.AddLine.PayloadJson)!;
        payload["arguments"]!["input"]!["productVariantId"] = variantId.ToString();
        payload["sourceResult"]!["lines"]![0]!["productVariantId"] = variantId.ToString();
        var command = sale.AddLine;
        command.PayloadJson = payload.ToJsonString();
        command.PayloadHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(command.PayloadJson)));

        var result = await service.SubmitAsync(command);

        result.Error.ShouldBe(OrderErrorCodes.ReplayCatalogItemNotFound);
        result.IsPermanentFailure.ShouldBeTrue();
    }

    private async Task<OrderEntity> CloudOrderAsync(Guid orderId)
    {
        OrderEntity order = null!;
        await WithUnfilteredUow(async () =>
            order = await GetRequiredService<IRepository<OrderEntity, Guid>>().GetAsync(orderId, includeDetails: true));
        return order;
    }

    private Task ChangeVariantAsync(Guid variantId, Action<ProductVariant> change) => WithUow(async () =>
    {
        var variants = GetRequiredService<IRepository<ProductVariant, Guid>>();
        var variant = await variants.GetAsync(variantId);
        change(variant);
        await variants.UpdateAsync(variant, autoSave: true);
    });

    private Task ChangeOptionBranchAsync(Shop shop, Action<ModifierOptionOrganizationUnit> change) => WithUnfilteredUow(async () =>
    {
        var links = GetRequiredService<IRepository<ModifierOptionOrganizationUnit, Guid>>();
        var link = await links.FirstAsync(x => x.ModifierOptionId == shop.OptionId && x.OrganizationUnitId == shop.BranchId);
        change(link);
        await links.UpdateAsync(link, autoSave: true);
    });

    private Task UpdateCostAsync(Guid variantId, Guid branchId, decimal cost) => WithUnfilteredUow(() =>
        GetRequiredService<ProductManager>().UpdateProductCostForOrganizationUnitAsync(variantId, branchId, cost, "TRY", Guid.NewGuid(), 2));

    /// <summary>Kiracı genelinde, bütün kanallarda, yalnız siparişteki ürüne uygulanan yüzde kampanyası.</summary>
    private async Task<Guid> CreateCampaignAsync(Shop shop, decimal percentage)
    {
        var id = Guid.NewGuid();
        await WithUow(async () =>
        {
            var campaign = new Campaign(id, $"Kampanya {id:N}", $"CMP-{id:N}"[..12], CampaignDiscountType.Percentage, percentage);
            campaign.SetProductVariants(new[] { shop.VariantId }, GetRequiredService<IGuidGenerator>());
            await GetRequiredService<IRepository<Campaign, Guid>>().InsertAsync(campaign, autoSave: true);
        });
        return id;
    }

    private Task ChangeCampaignAsync(Guid campaignId, Action<Campaign> change) => WithUow(async () =>
    {
        var campaigns = GetRequiredService<IRepository<Campaign, Guid>>();
        var campaign = await campaigns.GetAsync(campaignId);
        change(campaign);
        await campaigns.UpdateAsync(campaign, autoSave: true);
    });

    private Task SetActorBranchAsync(Shop shop, bool assigned) => WithUow(async () =>
    {
        var users = GetRequiredService<IRepository<IdentityUser, Guid>>();
        var user = await users.GetAsync(shop.UserId);
        if (assigned) user.AddOrganizationUnit(shop.BranchId);
        else user.RemoveOrganizationUnit(shop.BranchId);
        await users.UpdateAsync(user, autoSave: true);
    });

    /// <summary>Kutunun tek bir isteği (şube sabit, yazma otoritesi şube, aktör ve terminal oturumdan).</summary>
    private async Task RunOnBoxAsync(Shop shop, Func<Task> action)
    {
        var current = GetRequiredService<ICurrentOrganizationUnit>();
        var previous = current.Id;
        current.Change(shop.BranchId);
        try
        {
            await WithUow(async () =>
            {
                using var authority = GetRequiredService<IWriteAuthorityContext>().Change(WriteAuthority.Branch(shop.BranchId));
                using var actor = GetRequiredService<ICurrentPrincipalAccessor>().Change(new ClaimsPrincipal(
                    new ClaimsIdentity(new[] { new Claim(AbpClaimTypes.UserId, shop.UserId.ToString()) }, "box-pin")));
                using var terminal = GetRequiredService<ICurrentTerminal>().Change(shop.TerminalId, null);
                await action();
            });
        }
        finally { current.Change(previous); }
    }

    /// <summary>
    /// <see cref="RunOnBoxAsync"/> + outbox'a kaydedilen komuttan kutunun gönderici istemcisinin
    /// kurduğu zarf (bkz. <c>HttpSyncCommandClient</c>).
    /// </summary>
    private async Task<SubmitSyncCommandDto> OnBoxAsync(Shop shop, Func<Task> action)
    {
        await RunOnBoxAsync(shop, action);
        SyncCommand recorded = null!;
        await WithUnfilteredUow(async () =>
        {
            var query = await GetRequiredService<IRepository<SyncCommand, Guid>>().GetQueryableAsync();
            recorded = await query.Where(x => x.OrganizationUnitId == shop.BranchId).OrderByDescending(x => x.Seq).FirstAsync();
        });
        return new SubmitSyncCommandDto
        {
            CommandId = recorded.Id,
            PayloadHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(recorded.PayloadJson))),
            BoxId = shop.BoxId,
            Credential = shop.Credential,
            TenantId = recorded.TenantId,
            OrganizationUnitId = recorded.OrganizationUnitId,
            Seq = recorded.Seq,
            AggregateType = recorded.AggregateType,
            AggregateId = recorded.AggregateId,
            CommandName = recorded.CommandName,
            PayloadVersion = recorded.PayloadVersion,
            PayloadJson = recorded.PayloadJson,
            OccurredAt = recorded.OccurredAt,
            CatalogVersion = recorded.CatalogVersion,
            ActorUserId = recorded.ActorUserId,
            TerminalId = recorded.TerminalId,
            CausationCommandId = recorded.CausationCommandId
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
}
