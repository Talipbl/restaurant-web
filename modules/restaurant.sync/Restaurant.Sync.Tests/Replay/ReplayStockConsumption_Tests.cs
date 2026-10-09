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
using Restaurant.Inventory;
using Restaurant.Inventory.Entities;
using Restaurant.Inventory.Settings;
using Restaurant.Order.Dtos;
using Restaurant.Order.Services;
using Restaurant.Products.Entities;
using Restaurant.Products.Enums;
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
using Volo.Abp.Identity;
using Volo.Abp.Security.Claims;
using Volo.Abp.SettingManagement;
using Volo.Abp.Uow;
using Xunit;

namespace Restaurant.Sync.Tests.Replay;

/// <summary>
/// Kutu satışın stok kararını verir; bulut aynı satışı replay ederken
/// kendi bakiyesine bakıp bu kararı geri çevirmez. Kutu ile bulutun bakiyesi ayrışabilir (ayar
/// eşitleme gecikmesi, portaldan doğrudan stok yazma, hata); o durumda fiziksel olarak
/// gerçekleşmiş satışı reddetmek şubenin bütün kuyruğunu durdurur.
///
/// <para>
/// Kutu tarafı elle uydurulmaz: test host'u kutunun outbox modülünü yükler, satış aynı AppService'le
/// kutunun gerçek <c>SyncCommandInterceptor</c>'ından geçer ve buluta gönderilen zarf outbox'a
/// kaydedilen komuttur. Kutunun yerel satırları replay'den önce silinir (ayrı veritabanı taklidi).
/// </para>
/// </summary>
public class ReplayStockConsumption_Tests : SyncIntegrationTestBase
{
    /// <summary>
    /// Kutuda stoğa doğrudan bağlı ürün mutfağa gönderilir ve kutuda satış hareketi
    /// oluşur; replay'de bulut aynı miktarı bir kez düşer.
    /// </summary>
    [Fact]
    public async Task Kutuda_dogrudan_bagli_urun_mutfaga_gonderilir_ve_bulut_ayni_miktari_duser()
    {
        var shop = await ArrangeAsync();

        var sale = await SellOnBoxAsync(shop, shop.PepsiVariantId, quantity: 2m);

        sale.BoxSaleQuantities[shop.PepsiCardId].ShouldBe(-4m); // 2 adet × 2 kg, kutuda
        await ForgetBoxRowsAsync(shop, sale.OrderId, cloudBalances: new() { [shop.PepsiCardId] = 10m });

        foreach (var (command, result) in await ReplayAsync(sale.Commands))
        {
            result.Error.ShouldBeNull(command);
            result.Accepted.ShouldBeTrue(command);
        }
        (await SaleQuantitiesAsync(shop))[shop.PepsiCardId].ShouldBe(sale.BoxSaleQuantities[shop.PepsiCardId]);
        (await BalanceAsync(shop.PepsiCardId)).ShouldBe(6m);
    }

    /// <summary>Kutuda menü ürünü mutfağa gönderilir; her bileşen için satış hareketi oluşur.</summary>
    [Fact]
    public async Task Kutuda_menu_mutfaga_gonderilir_ve_her_bilesen_icin_hareket_olusur()
    {
        var shop = await ArrangeAsync(withMenu: true);

        var sale = await SellOnBoxAsync(shop, shop.MenuVariantId!.Value, quantity: 1m);

        sale.BoxSaleQuantities[shop.PepsiCardId].ShouldBe(-2m);
        sale.BoxSaleQuantities[shop.FriesCardId!.Value].ShouldBe(-0.5m);
        await ForgetBoxRowsAsync(shop, sale.OrderId, cloudBalances: new()
        {
            [shop.PepsiCardId] = 10m,
            [shop.FriesCardId.Value] = 10m
        });

        foreach (var (command, result) in await ReplayAsync(sale.Commands))
        {
            result.Accepted.ShouldBeTrue(command);
        }
        var cloud = await SaleQuantitiesAsync(shop);
        cloud[shop.PepsiCardId].ShouldBe(-2m);
        cloud[shop.FriesCardId.Value].ShouldBe(-0.5m);
    }

    /// <summary>
    /// Kutu stok varken sattı; bulutun bakiyesi ayrışıp 1 kg'a inmiş. Satış kabul edilir,
    /// bakiye eksiye düşer, eksik miktar günlüğe yazılır. Eksi stok ayarı kapalı.
    /// </summary>
    [Fact]
    public async Task Bulut_bakiyesi_yetmese_de_kutuda_kabul_edilmis_satis_replay_de_kabul_edilmeli()
    {
        var shop = await ArrangeAsync();
        var sale = await SellOnBoxAsync(shop, shop.PepsiVariantId, quantity: 2m);
        await ForgetBoxRowsAsync(shop, sale.OrderId, cloudBalances: new() { [shop.PepsiCardId] = 1m });

        foreach (var (command, result) in await ReplayAsync(sale.Commands))
        {
            result.Error.ShouldBeNull(command);
            result.Accepted.ShouldBeTrue(command);
        }
        (await BalanceAsync(shop.PepsiCardId)).ShouldBe(-3m);

        // Eksik miktar = 4 kg tüketim − 1 kg bakiye = 3 kg.
        var fireCommandId = sale.Commands.Single(x => x.CommandName == "FireLines").CommandId;
        var warning = GetRequiredService<CapturedLogs>().Entries.Where(x =>
            x.Level == Microsoft.Extensions.Logging.LogLevel.Warning &&
            x.Message.Contains(fireCommandId.ToString())).ShouldHaveSingleItem();
        warning.Message.ShouldContain($"OrganizationUnitId={shop.BranchId}");
        warning.Message.ShouldContain($"IngredientId={shop.PepsiCardId}");
        // Ondalık ölçeği değişebilir (3, 3.00): sayı ve birim ayrıştırılarak karşılaştırılır.
        var shortfall = System.Text.RegularExpressions.Regex.Match(warning.Message, @"Shortfall=([0-9.,]+) (\S+),");
        shortfall.Success.ShouldBeTrue(warning.Message);
        decimal.Parse(shortfall.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture).ShouldBe(3m);
        shortfall.Groups[2].Value.ShouldBe("kg");
    }

    /// <summary>
    /// Dondurulmuş plan ayarları kapalıyken (varsayılan) art arda iki satış. Bulut birinci satışın
    /// stoğunu düşerken bağlı hammadde tanımının değişiklik zamanı da ilerler; replay koruması bunu
    /// "satıştan sonra merkezde değişiklik" sayarsa ikinci sipariş kalıcı reddedilir. Merkezde değişiklik yok.
    /// </summary>
    [Fact]
    public async Task Ayarlar_kapaliyken_art_arda_iki_satis_replay_de_kabul_edilmeli()
    {
        var shop = await ArrangeAsync();
        var first = await SellOnBoxAsync(shop, shop.PepsiVariantId, quantity: 1m);
        var second = await SellOnBoxAsync(shop, shop.PepsiVariantId, quantity: 1m);
        await ForgetBoxRowsAsync(shop, first.OrderId, cloudBalances: new() { [shop.PepsiCardId] = 10m });
        await ForgetBoxRowsAsync(shop, second.OrderId, cloudBalances: new());

        foreach (var (command, result) in await ReplayAsync(first.Commands.Concat(second.Commands)))
        {
            result.Error.ShouldBeNull(command);
            result.Accepted.ShouldBeTrue(command);
        }
        (await BalanceAsync(shop.PepsiCardId)).ShouldBe(6m); // 10 − 2 × 2 kg
    }

    /// <summary>
    /// Kararı kutu verir. Kutuda stok yetersizken eksi stok ayarı kapalıysa mutfağa gönderme
    /// reddedilir; satış kutuda olmadığı için outbox'a komut yazılmaz.
    /// </summary>
    [Fact]
    public async Task Kutuda_stok_yetersizse_mutfaga_gonderme_reddedilir_ve_komut_yazilmaz()
    {
        var shop = await ArrangeAsync(pepsiStock: 1m);
        var orders = GetRequiredService<IOrderAppService>();
        OrderDto order = null!;
        await OnBoxAsync(shop, async () => order = await orders.CreateAsync(new CreateOrderDto { ServiceType = 2, SalesChannel = 1 }));
        await OnBoxAsync(shop, async () => order = await orders.AddLineAsync(order.Id,
            new AddOrderLineDto { ProductVariantId = shop.PepsiVariantId, Quantity = 2m }));

        var exception = await Should.ThrowAsync<BusinessException>(() => RunOnBoxAsync(shop, () =>
            orders.FireLinesAsync(order.Id, new OrderLineIdsDto { LineIds = { order.Lines.Single().Id } })));

        exception.Code.ShouldBe("Inventory:BulkInsufficientStock");
        (await LastRecordedAsync(shop)).CommandName.ShouldBe("AddLine");
        (await BalanceAsync(shop.PepsiCardId)).ShouldBe(1m);
    }

    /// <summary>
    /// Uçtan uca: kutu satırı eklerken dondurduğu tüketim planını komutun yüküne ekler; merkez tüketim
    /// tanımlarını SONRA değiştirir; bulut YÜKTEKİ planı kendi satır kimliğiyle kaydeder. Yükteki miktar
    /// testte 2'den 3'e çevrilir: 3 bulması bulutun eklentiyi kullandığını kanıtlar.
    /// <para>
    /// Değişiklik olarak hammadde tanımına birim dönüşümü eklenir: bu test host'unda tarif satırının
    /// yabancı anahtarı başka (boş) bir tanım tablosuna gittiği için satırlı tarif kurulamaz. Reçete
    /// senaryosu <c>OrderLineFiredEventHandler_Tests.Replay_Should_Use_The_Plan_Carried_From_The_Box_Not_The_Later_Recipe</c>'dedir.
    /// </para>
    /// </summary>
    [Fact]
    public async Task Bulut_kutunun_yukle_tasidigi_tuketim_planini_kullanmali()
    {
        await SetFrozenPlanSettingsAsync("true");
        try
        {
            var shop = await ArrangeAsync();
            var (orderId, create, addLine) = await AddLineOnBoxAsync(shop);

            using (var payload = JsonDocument.Parse(addLine.PayloadJson))
            {
                var plans = payload.RootElement.GetProperty("attachments").GetProperty("inventory.orderLineConsumptionPlans");
                plans.GetArrayLength().ShouldBe(1);
                plans[0].GetProperty("requirements")[0].GetProperty("quantity").GetDecimal().ShouldBe(2m);
            }
            addLine = WithCarriedQuantity(addLine, 3m);

            await ForgetBoxRowsAsync(shop, orderId, cloudBalances: new());
            await ChangeDefinitionAsync(shop);

            foreach (var (command, result) in await ReplayAsync(new[] { create, addLine }))
            {
                result.Error.ShouldBeNull(command);
                result.Accepted.ShouldBeTrue(command);
            }
            await WithUnfilteredUow(async () =>
            {
                var cloudPlan = (await GetRequiredService<IRepository<OrderLineConsumptionPlan, Guid>>()
                    .GetListAsync(x => x.OrderId == orderId, includeDetails: true)).Single();
                cloudPlan.Requirements.Single().Quantity.ShouldBe(3m); // yükteki plan; yeniden çözülse 2 olurdu
            });
        }
        finally
        {
            await SetFrozenPlanSettingsAsync("false");
        }
    }

    /// <summary>
    /// Korunan davranış: dondurulmuş plan ayarları kapalıyken plan yoktur ve replay tüketimi yeniden
    /// çözer; satıştan sonra tüketimi etkileyen bir tanım değişikliği (birim dönüşümü) varsa sessizce
    /// düşmek yerine koruma reddeder.
    /// </summary>
    [Fact]
    public async Task Ayarlar_kapaliyken_sonradan_degisen_tanim_replay_i_bugunku_gibi_reddetmeli()
    {
        var shop = await ArrangeAsync();
        var (orderId, create, addLine) = await AddLineOnBoxAsync(shop);
        using (var payload = JsonDocument.Parse(addLine.PayloadJson))
        {
            payload.RootElement.TryGetProperty("attachments", out _).ShouldBeFalse();
        }

        await ForgetBoxRowsAsync(shop, orderId, cloudBalances: new());
        await ChangeDefinitionAsync(shop);

        var results = await ReplayAsync(new[] { create, addLine });

        // Koruma her sipariş komutuna bakar: ilk komut (sipariş açma) reddedilir, sonrakiler kuyruk
        // kilitlendiği için bekler.
        results.Single(x => x.Command == "CreateOrder").Result.Error.ShouldBe("Sync:Replay:CatalogMismatch");
        results.Single(x => x.Command == "AddLine").Result.Error.ShouldBe("Sync:Replay:Blocked");
    }

    /// <summary>
    /// Tüketimi etkilemeyen bir merkez değişikliği (açıklama) ayarlar kapalıyken de replay'i
    /// reddettirmez.
    /// </summary>
    [Fact]
    public async Task Ayarlar_kapaliyken_yalniz_aciklama_degisirse_replay_kabul_edilmeli()
    {
        var shop = await ArrangeAsync();
        var (orderId, create, addLine) = await AddLineOnBoxAsync(shop);
        await ForgetBoxRowsAsync(shop, orderId, cloudBalances: new());
        await ChangeDefinitionDescriptionAsync(shop);

        foreach (var (command, result) in await ReplayAsync(new[] { create, addLine }))
        {
            result.Error.ShouldBeNull(command);
            result.Accepted.ShouldBeTrue(command);
        }
    }

    /// <summary>
    /// Kayda alınan davranış: dondurulmuş plan ayarları kapalıyken (varsayılan) kesintide silinen
    /// ürünün satırı kutunun değerleriyle yazılır, ama bulut mutfağa göndermede tüketimi yeniden
    /// çözerken silinmiş varyantı bulamaz. Yanıt geçici rettir; ürün geri alınmadıkça komut yeniden
    /// denenir ve şubenin kuyruğu bekler. Bekleyen bulgu: docs/analysis/sync-bekleyen-bulgular.md.
    /// </summary>
    [Fact]
    public async Task Ayarlar_kapaliyken_kesintide_silinen_urunun_stok_dusumu_bugunku_gibi_gecici_reddedilmeli()
    {
        var shop = await ArrangeAsync();
        var sale = await SellOnBoxAsync(shop, shop.PepsiVariantId, quantity: 2m);
        await ForgetBoxRowsAsync(shop, sale.OrderId, cloudBalances: new() { [shop.PepsiCardId] = 10m });
        await WithUow(() => GetRequiredService<IRepository<ProductVariant, Guid>>().DeleteAsync(shop.PepsiVariantId, autoSave: true));

        var results = await ReplayAsync(sale.Commands);

        results.Single(x => x.Command == "CreateOrder").Result.Accepted.ShouldBeTrue();
        results.Single(x => x.Command == "AddLine").Result.Accepted.ShouldBeTrue();
        var fire = results.Single(x => x.Command == "FireLines").Result;
        fire.Error.ShouldBe(SyncErrorCodes.ReplayExecutionFailed);
        fire.IsPermanentFailure.ShouldBeFalse();
    }

    // ---------------------------------------------------------------- kurulum ve yardımcılar

    private sealed record Shop(Guid BranchId, Guid UserId, Guid BoxId, string Credential, Guid TerminalId,
        Guid PepsiDefinitionId, Guid PepsiVariantId, Guid PepsiCardId,
        Guid? FriesCardId, Guid? MenuVariantId);

    private sealed record BoxSale(Guid OrderId, IReadOnlyList<SubmitSyncCommandDto> Commands,
        IReadOnlyDictionary<Guid, decimal> BoxSaleQuantities);

    /// <summary>
    /// Pepsi: stoğa doğrudan bağlı, adet başına 2 kg. Menü (isteğe bağlı): 1 Pepsi + 1 patates
    /// (adet başına 0,5 kg). Kartların bakiyesi 10 kg (Pepsi için <paramref name="pepsiStock"/>).
    /// </summary>
    private async Task<Shop> ArrangeAsync(bool withMenu = false, decimal pepsiStock = 10m)
    {
        var now = DateTime.Now;
        var branchId = Guid.NewGuid();
        var userId = Guid.NewGuid();
        var suffix = Guid.NewGuid().ToString("N")[..8];
        Guid boxId = default, terminalId = default, pepsiDefinitionId = default, pepsiVariantId = default, pepsiCardId = default;
        Guid? friesCardId = null, menuVariantId = null;
        string credential = string.Empty;

        await WithUow(async () =>
        {
            await GetRequiredService<OrganizationUnitManager>().CreateAsync(new OrganizationUnit(branchId, $"Stok şubesi {branchId:N}"));
            var user = new IdentityUser(userId, $"replay-stock-{userId:N}", $"{userId:N}@test.local");
            user.AddOrganizationUnit(branchId);
            await GetRequiredService<IRepository<IdentityUser, Guid>>().InsertAsync(user, autoSave: true);
            await GetRequiredService<IRepository<BusinessDay, Guid>>().InsertAsync(
                new BusinessDay(Guid.NewGuid(), branchId, DateOnly.FromDateTime(now), now.AddHours(-1), userId)
                    { CreationTime = now.AddHours(-1) }, autoSave: true);

            var category = new ProductCategory(Guid.NewGuid(), $"Kategori {suffix}", $"CAT-{suffix}");
            category.SetTaxRate(0);
            await GetRequiredService<IRepository<ProductCategory, Guid>>().InsertAsync(category, autoSave: true);

            (pepsiDefinitionId, pepsiVariantId, pepsiCardId) =
                await CreateDirectStockProductAsync(branchId, category.Id, $"Pepsi {suffix}", 2m, pepsiStock, availableForSale: true);
            if (withMenu)
            {
                var (_, friesVariantId, friesCard) =
                    await CreateDirectStockProductAsync(branchId, category.Id, $"Patates {suffix}", 0.5m, 10m, availableForSale: false);
                friesCardId = friesCard;

                var menu = new Product(Guid.NewGuid(), $"Menü {suffix}", $"MNU-{suffix}", category.Id);
                menu.SetTaxRate(0);
                await GetRequiredService<IRepository<Product, Guid>>().InsertAsync(menu, autoSave: true);
                var menuVariant = new ProductVariant(Guid.NewGuid(), menu.Id, null, $"MV-{suffix}", 60m, "adet", "TRY", true);
                menuVariant.SetStockMode(ProductStockMode.Composite, null, null, null);
                await GetRequiredService<IRepository<ProductVariant, Guid>>().InsertAsync(menuVariant, autoSave: true);
                var components = GetRequiredService<IRepository<ProductComponent, Guid>>();
                await components.InsertAsync(new ProductComponent(Guid.NewGuid(), menuVariant.Id, pepsiVariantId, 1m), autoSave: true);
                await components.InsertAsync(new ProductComponent(Guid.NewGuid(), menuVariant.Id, friesVariantId, 1m), autoSave: true);
                var availability = new ProductOrganizationUnit(Guid.NewGuid(), menuVariant.Id, branchId);
                availability.Enable();
                await GetRequiredService<IRepository<ProductOrganizationUnit, Guid>>().InsertAsync(availability, autoSave: true);
                menuVariantId = menuVariant.Id;
            }

            var box = await GetRequiredService<BranchBoxManager>().CreateAsync(branchId, $"Stok kutusu {suffix}");
            boxId = box.Id;
            var terminal = new HardwareTerminal(Guid.NewGuid(), branchId, box.Id, $"Stok terminali {suffix}");
            await GetRequiredService<IRepository<HardwareTerminal, Guid>>().InsertAsync(terminal, autoSave: true);
            terminalId = terminal.Id;
        });
        await WithUnfilteredUow(async () =>
        {
            var token = await GetRequiredService<BranchBoxManager>().IssueEnrollmentTokenAsync(boxId);
            credential = (await GetRequiredService<BranchBoxManager>().EnrollAsync(boxId, token)).Credential;

            // Kutu kataloğu kurulum bittikten sonra eşitledi: siparişler bu sürümle damgalanır. Kayıt
            // olmasaydı damga boş kalır ve koruma her sipariş komutunu YALNIZ bu yüzden reddederdi.
            // Kutunun sürüm sağlayıcısı yapılandırmadaki şubeye bakar (SyncTestData.BranchId).
            var state = new CatalogSyncState(Guid.NewGuid(), SyncTestData.BranchId);
            state.RecordSuccess(DateTime.Now, DateTime.Now);
            await GetRequiredService<IRepository<CatalogSyncState, Guid>>().InsertAsync(state, autoSave: true);
        });

        return new Shop(branchId, userId, boxId, credential, terminalId, pepsiDefinitionId, pepsiVariantId, pepsiCardId,
            friesCardId, menuVariantId);
    }

    private async Task<(Guid DefinitionId, Guid VariantId, Guid CardId)> CreateDirectStockProductAsync(
        Guid branchId, Guid categoryId, string name, decimal quantityPerUnit, decimal stock, bool availableForSale)
    {
        var code = Guid.NewGuid().ToString("N")[..8];
        var definition = new IngredientDefinition(Guid.NewGuid(), name, $"ING-{code}", new UnitOfMeasure("kg", "Kilogram", UnitType.Weight));
        await GetRequiredService<IRepository<IngredientDefinition, Guid>>().InsertAsync(definition, autoSave: true);

        var product = new Product(Guid.NewGuid(), name, $"PRD-{code}", categoryId);
        product.SetTaxRate(0);
        await GetRequiredService<IRepository<Product, Guid>>().InsertAsync(product, autoSave: true);
        var variant = new ProductVariant(Guid.NewGuid(), product.Id, null, $"VAR-{code}", 25m, "adet", "TRY", true);
        variant.SetStockMode(ProductStockMode.DirectStockLink, definition.Id, quantityPerUnit, "kg");
        await GetRequiredService<IRepository<ProductVariant, Guid>>().InsertAsync(variant, autoSave: true);
        if (availableForSale)
        {
            var availability = new ProductOrganizationUnit(Guid.NewGuid(), variant.Id, branchId);
            availability.Enable();
            await GetRequiredService<IRepository<ProductOrganizationUnit, Guid>>().InsertAsync(availability, autoSave: true);
        }

        var card = new Ingredient(IngredientStockCardId.Create(null, definition.Id, branchId), definition.Id, 10m)
            { OrganizationUnitId = branchId };
        card.AdjustStock(stock, "Açılış stoğu");
        await GetRequiredService<IRepository<Ingredient, Guid>>().InsertAsync(card, autoSave: true);
        return (definition.Id, variant.Id, card.Id);
    }

    /// <summary>Kutuda sipariş açılır, satır eklenir ve mutfağa gönderilir; kutunun satış hareketleri okunur.</summary>
    private async Task<BoxSale> SellOnBoxAsync(Shop shop, Guid variantId, decimal quantity)
    {
        var orders = GetRequiredService<IOrderAppService>();
        OrderDto order = null!;
        var create = await OnBoxAsync(shop, async () => order = await orders.CreateAsync(new CreateOrderDto { ServiceType = 2, SalesChannel = 1 }));
        var addLine = await OnBoxAsync(shop, async () => order = await orders.AddLineAsync(order.Id,
            new AddOrderLineDto { ProductVariantId = variantId, Quantity = quantity }));
        var fire = await OnBoxAsync(shop, () => orders.FireLinesAsync(order.Id, new OrderLineIdsDto { LineIds = { order.Lines.Single().Id } }));

        return new BoxSale(order.Id, new[] { create, addLine, fire }, await SaleQuantitiesAsync(shop));
    }

    private async Task<(Guid OrderId, SubmitSyncCommandDto Create, SubmitSyncCommandDto AddLine)> AddLineOnBoxAsync(Shop shop)
    {
        var orders = GetRequiredService<IOrderAppService>();
        OrderDto order = null!;
        var create = await OnBoxAsync(shop, async () => order = await orders.CreateAsync(new CreateOrderDto { ServiceType = 2, SalesChannel = 1 }));
        var addLine = await OnBoxAsync(shop, () => orders.AddLineAsync(order.Id,
            new AddOrderLineDto { ProductVariantId = shop.PepsiVariantId, Quantity = 2m }));
        return (order.Id, create, addLine);
    }

    /// <summary>
    /// Kutunun yerel satırları (sipariş, plan, satış hareketi, parti) bulutta yoktur: silinir. Bulutun
    /// kart bakiyeleri verilen değere ayarlanır (kutudan ayrışmış bulut bakiyesi).
    /// <para>
    /// Stok hareketi, parti ve bakiye YALNIZ <paramref name="cloudBalances"/>'taki kartlar için
    /// sıfırlanır. Boş liste verilirse kutunun stok hareketleri yerinde kalır; mutfağa gönderme (stok
    /// düşümü) içeren bir testte boş liste vermek kutu ile bulutun hareketlerini birlikte saydırır.
    /// </para>
    /// </summary>
    private async Task ForgetBoxRowsAsync(Shop shop, Guid orderId, Dictionary<Guid, decimal> cloudBalances)
    {
        await WithUnfilteredUow(async () =>
        {
            using var softDelete = GetRequiredService<IDataFilter>().Disable<ISoftDelete>();
            var plans = GetRequiredService<IRepository<OrderLineConsumptionPlan, Guid>>();
            foreach (var plan in await plans.GetListAsync(x => x.OrderId == orderId, includeDetails: true))
            {
                await plans.HardDeleteAsync(plan, autoSave: true);
            }
            var orders = GetRequiredService<IRepository<Restaurant.Order.Entities.Order, Guid>>();
            await orders.HardDeleteAsync(await orders.GetAsync(orderId, includeDetails: true), autoSave: true);

            foreach (var (cardId, balance) in cloudBalances)
            {
                await (await GetRequiredService<IRepository<StockTransaction, Guid>>().GetQueryableAsync())
                    .Where(x => x.IngredientId == cardId).ExecuteDeleteAsync();
                await (await GetRequiredService<IRepository<StockBatch, Guid>>().GetQueryableAsync())
                    .Where(x => x.IngredientId == cardId).ExecuteDeleteAsync();
                await (await GetRequiredService<IRepository<Ingredient, Guid>>().GetQueryableAsync())
                    .Where(x => x.Id == cardId).ExecuteUpdateAsync(u => u.SetProperty(x => x.CurrentStock, balance));
            }
        });
    }

    /// <summary>MERKEZ: satış kutuda yapıldıktan sonra tanıma birim dönüşümü eklenir (tüketimi etkiler).</summary>
    private async Task ChangeDefinitionAsync(Shop shop)
    {
        var current = GetRequiredService<ICurrentOrganizationUnit>();
        var previous = current.Id;
        current.Change(shop.BranchId);
        try
        {
            await WithUow(() => GetRequiredService<Restaurant.Inventory.Services.IIngredientAppService>().AddUnitConversionAsync(
                shop.PepsiCardId, new Restaurant.Inventory.Dtos.IngredientDtos.CreateIngredientUnitConversionDto { UnitCode = "g" }));
        }
        finally { current.Change(previous); }
    }

    /// <summary>MERKEZ: satıştan sonra yalnız tanımın açıklaması değişir (tüketimi etkilemez).</summary>
    private async Task ChangeDefinitionDescriptionAsync(Shop shop)
    {
        await WithUow(async () =>
        {
            var definitions = GetRequiredService<IRepository<IngredientDefinition, Guid>>();
            var definition = await definitions.GetAsync(shop.PepsiDefinitionId);
            definition.SetDescription("Merkezde satıştan sonra düzenlendi");
            await definitions.UpdateAsync(definition, autoSave: true);
        });
    }

    /// <summary>Kutunun yüküne eklenen plandaki miktarı değiştirir ve yükün hash'ini yeniden hesaplar.</summary>
    private static SubmitSyncCommandDto WithCarriedQuantity(SubmitSyncCommandDto command, decimal quantity)
    {
        var payload = JsonNode.Parse(command.PayloadJson)!;
        payload["attachments"]!["inventory.orderLineConsumptionPlans"]![0]!["requirements"]![0]!["quantity"] = quantity;
        var json = payload.ToJsonString();
        command.PayloadJson = json;
        command.PayloadHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(json)));
        return command;
    }

    private async Task<List<(string Command, SubmitSyncCommandResultDto Result)>> ReplayAsync(IEnumerable<SubmitSyncCommandDto> commands)
    {
        var service = GetRequiredService<ISyncCommandAppService>();
        var results = new List<(string, SubmitSyncCommandResultDto)>();
        foreach (var command in commands)
        {
            results.Add((command.CommandName, await service.SubmitAsync(command)));
        }
        return results;
    }

    private async Task<Dictionary<Guid, decimal>> SaleQuantitiesAsync(Shop shop)
    {
        var cards = new[] { shop.PepsiCardId, shop.FriesCardId ?? Guid.Empty };
        Dictionary<Guid, decimal> result = null!;
        await WithUnfilteredUow(async () =>
        {
            result = (await GetRequiredService<IRepository<StockTransaction, Guid>>().GetListAsync(x =>
                    cards.Contains(x.IngredientId) && x.Type == StockTransactionType.Sale))
                .GroupBy(x => x.IngredientId).ToDictionary(x => x.Key, x => x.Sum(t => t.Quantity));
        });
        return result;
    }

    private async Task<decimal> BalanceAsync(Guid cardId)
    {
        decimal balance = 0;
        await WithUnfilteredUow(async () =>
            balance = (await GetRequiredService<IRepository<Ingredient, Guid>>().GetAsync(cardId)).CurrentStock);
        return balance;
    }

    private async Task SetFrozenPlanSettingsAsync(string value)
    {
        await WithUow(async () =>
        {
            var settings = GetRequiredService<ISettingManager>();
            await settings.SetGlobalAsync(InventorySettings.CaptureFrozenConsumptionPlans, value);
            await settings.SetGlobalAsync(InventorySettings.UseFrozenConsumptionPlans, value);
        });
    }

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
        var recorded = await LastRecordedAsync(shop);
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

    private async Task<SyncCommand> LastRecordedAsync(Shop shop)
    {
        SyncCommand recorded = null!;
        await WithUnfilteredUow(async () =>
        {
            var query = await GetRequiredService<IRepository<SyncCommand, Guid>>().GetQueryableAsync();
            recorded = await query.Where(x => x.OrganizationUnitId == shop.BranchId).OrderByDescending(x => x.Seq).FirstAsync();
        });
        return recorded;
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
