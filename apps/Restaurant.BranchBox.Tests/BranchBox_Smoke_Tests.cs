using System;
using System.Linq;
using System.Net;
using System.Security.Claims;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Restaurant.Order;
using Restaurant.Order.Dtos;
using Restaurant.Order.Services;
using Restaurant.Products.Dtos;
using Restaurant.Products.Entities;
using Restaurant.Products.Enums;
using Restaurant.Products.Services;
using Restaurant.Devices.Dtos;
using Restaurant.Devices.Services;
using Restaurant.Shared.Data;
using Restaurant.Shared.Enums;
using Restaurant.Shared.Organizations;
using Restaurant.Sync;
using Restaurant.Sync.Entities;
using Shouldly;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Identity;
using Volo.Abp.MultiTenancy;
using Volo.Abp.Security.Claims;
using Volo.Abp.Auditing;
using Xunit;

namespace Restaurant.BranchBox.Tests;

/// <summary>
/// Kutu host'unun smoke testi (REST-278 kabul kriteri). Doğruladığı şey iş kuralları DEĞİL —
/// onların testi kendi modüllerinde. Buradaki soru şu: <b>modüller kutunun içinde doğru
/// yükleniyor mu ve kutuya özgü davranışlar çalışıyor mu?</b>
///
/// Bu testin var olma sebebi somut: kutu, bulut host'uyla aynı modülleri referanslıyor ama farklı
/// bir kompozisyonla (tema yok, Account yok, OpenIddict sunucusu yok, tenant resolver yok). Bu
/// kompozisyonun bozulduğu ancak uygulama ayağa kalkarken anlaşılır ve derleme bunu yakalamaz.
/// </summary>
public class BranchBox_Smoke_Tests : BranchBoxIntegrationTestBase
{
    /* ========================================
     * KOMPOZİSYON VE KUTUYA ÖZGÜ DAVRANIŞ
     * ======================================== */

    /// <summary>Host ayağa kalkıyorsa modül grafiği çözülmüş demektir; bu testin varlığı bile bir kanıttır.</summary>
    [Fact]
    public async Task Box_Should_Serve_Health_Without_Authentication()
    {
        var response = await Client.GetAsync("/health");

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    /// <summary>
    /// Test host'unun bulut adresi bilerek ulaşılamazdır. Buna rağmen statik POS kabuğu ve health
    /// ayaktadır; kutunun yerel hizmet hattında bulut başlangıç bağımlılığı yoktur.
    /// </summary>
    [Fact]
    public async Task Box_Should_Serve_App_When_Cloud_Is_Unreachable()
    {
        var response = await Client.GetAsync("/app");

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await response.Content.ReadAsStringAsync()).ShouldContain("branchbox-app");
    }

    /// <summary>
    /// ABP action auditing DTO parametrelerini kaydeder. Bu sözleşme testi, provizyon token'ı veya
    /// heartbeat credential'ının ileride yanlışlıkla audit log'a geri girmesini engeller.
    /// </summary>
    [Fact]
    public void Box_Secrets_Should_Be_Excluded_From_Auditing()
    {
        typeof(BranchBoxSecretDto).GetProperty(nameof(BranchBoxSecretDto.Secret))!
            .IsDefined(typeof(DisableAuditingAttribute), inherit: true).ShouldBeTrue();
        typeof(EnrollBranchBoxDto).GetProperty(nameof(EnrollBranchBoxDto.EnrollmentToken))!
            .IsDefined(typeof(DisableAuditingAttribute), inherit: true).ShouldBeTrue();
        typeof(BranchBoxHeartbeatDto).GetProperty(nameof(BranchBoxHeartbeatDto.Credential))!
            .IsDefined(typeof(DisableAuditingAttribute), inherit: true).ShouldBeTrue();
        typeof(EnrollBranchBoxResultDto).GetProperty(nameof(EnrollBranchBoxResultDto.Credential))!
            .IsDefined(typeof(DisableAuditingAttribute), inherit: true).ShouldBeTrue();

        typeof(BranchBoxAppService).GetMethod(nameof(BranchBoxAppService.EnrollAsync))!
            .IsDefined(typeof(DisableAuditingAttribute), inherit: true).ShouldBeTrue();
        typeof(BranchBoxAppService).GetMethod(nameof(BranchBoxAppService.HeartbeatAsync))!
            .IsDefined(typeof(DisableAuditingAttribute), inherit: true).ShouldBeTrue();
        // bkz. REST-322 - sır üreten iki uç host yüzeyine taşındı; koruma onlarla birlikte
        // taşınmalıydı, yoksa kimlik sırrı yeni yüzeyde sessizce denetim kaydına girerdi.
        typeof(HostBranchBoxAppService).GetMethod(nameof(HostBranchBoxAppService.IssueEnrollmentTokenAsync))!
            .IsDefined(typeof(DisableAuditingAttribute), inherit: true).ShouldBeTrue();
        typeof(HostBranchBoxAppService).GetMethod(nameof(HostBranchBoxAppService.RotateCredentialAsync))!
            .IsDefined(typeof(DisableAuditingAttribute), inherit: true).ShouldBeTrue();
    }

    /// <summary>
    /// Kutu, referansladığı modüllerin TÜM controller'larını değil, yalnızca beyaz listedekileri
    /// sunar. Şube ağı güvenilir bir ağ değil; kiracı ve host yönetimi uç noktaları kutuda
    /// bulunmamalı.
    /// </summary>
    [Theory]
    [InlineData("/api/shared/tenant-domains")]
    [InlineData("/api/shared/admin/tenant-profiles")]
    [InlineData("/api/onboarding")]
    [InlineData("/api/shared/organization-units")]
    [InlineData("/api/shared/user-password")]
    [InlineData("/api/identity/users")]
    public async Task Box_Should_Not_Expose_Tenant_Or_Host_Management_Endpoints(string path)
    {
        var response = await Client.GetAsync(path);

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    /// <summary>Beyaz listedeki uç noktalar map'lenmiş olmalı - 404 DIŞINDA bir şey dönmeli.</summary>
    [Theory]
    [InlineData("/api/order/orders")]
    [InlineData("/api/products")]
    [InlineData("/api/shared/business-days")]
    public async Task Box_Should_Expose_Sales_Endpoints(string path)
    {
        var response = await Client.GetAsync(path);

        response.StatusCode.ShouldNotBe(HttpStatusCode.NotFound);
    }

    /// <summary>
    /// Kiracı istekten çözülmez, yapılandırmadan sabitlenir. Bu, kutuda "?__tenant=" ile kimlik
    /// doğrulamayı ezme yüzeyinin hiç oluşmamasının sebebidir (REST-245'in kutudaki karşılığı).
    /// </summary>
    [Fact]
    public void Box_Should_Fix_Tenant_And_Branch_From_Configuration()
    {
        using var scope = ServiceProvider.CreateScope();
        var options = scope.ServiceProvider
            .GetRequiredService<Microsoft.Extensions.Options.IOptions<BranchBoxOptions>>().Value;

        options.TenantId.ShouldBe(BranchBoxTestData.TenantId);
        options.OrganizationUnitId.ShouldBe(BranchBoxTestData.OrganizationUnitId);
    }

    [Fact]
    public void Box_Should_Reject_Missing_Tenant_Configuration()
    {
        var options = new BranchBoxOptions
        {
            OrganizationUnitId = BranchBoxTestData.OrganizationUnitId
        };

        Should.Throw<InvalidOperationException>(options.Validate)
            .Message.ShouldContain("BranchBox:TenantId");
    }

    [Fact]
    public void Box_Should_Reject_Missing_Branch_Configuration()
    {
        var options = new BranchBoxOptions
        {
            TenantId = BranchBoxTestData.TenantId
        };

        Should.Throw<InvalidOperationException>(options.Validate)
            .Message.ShouldContain("BranchBox:OrganizationUnitId");
    }

    /* ========================================
     * SATIŞ AKIŞI: SİPARİŞ AÇ → SATIR EKLE → KAPAT
     * ======================================== */

    /// <summary>
    /// REST-278'in kabul kriteri. Order, Product ve Shared modüllerinin kutu içinde birlikte
    /// çalıştığını uçtan uca gösterir: sipariş açılıyor, ürün varyantı çözülüp satır ekleniyor,
    /// ödeme alınıp sipariş kapanıyor.
    /// </summary>
    [Fact]
    public async Task Box_Should_Run_Order_Lifecycle_End_To_End()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            using var scope = ServiceProvider.CreateScope();
            var currentTenant = scope.ServiceProvider.GetRequiredService<ICurrentTenant>();
            var principalAccessor = scope.ServiceProvider.GetRequiredService<ICurrentPrincipalAccessor>();
            var currentOu = scope.ServiceProvider.GetRequiredService<ICurrentOrganizationUnit>();
            var orderAppService = scope.ServiceProvider.GetRequiredService<IOrderAppService>();

            var branchId = await SeedBranchAsync(scope.ServiceProvider);
            currentOu.Change(branchId);

            using (currentTenant.Change(null))
            {
                var variantId = await SeedProductVariantAsync(scope.ServiceProvider);

                var order = await orderAppService.CreateAsync(new CreateOrderDto
                {
                    ServiceType = (int)ServiceType.Takeaway,
                    SalesChannel = (int)SalesChannel.InStore
                });

                order.ShouldNotBeNull();
                order.OrderNumber.ShouldNotBeNullOrWhiteSpace();

                var withLine = await orderAppService.AddLineAsync(order.Id, new AddOrderLineDto
                {
                    ProductVariantId = variantId,
                    Quantity = 2
                });

                withLine.Lines.Count.ShouldBe(1);
                withLine.TotalAmount.ShouldBeGreaterThan(0);

                // Sipariş yalnızca karşılama tamamlandığında kapanabilir (bkz. Order.Close):
                // tüm satırlar terminal durumda olmalı. Kasa satışında doğrudan teslim yolu kullanılır.
                var lineIds = new OrderLineIdsDto { LineIds = withLine.Lines.Select(l => l.Id).ToList() };
                await orderAppService.DeliverLinesDirectlyAsync(order.Id, lineIds);

                // Ödemeyi FİİLEN ALAN kullanıcı Payment kaydına yazılır (bkz. Payment.ReceivedByUserId),
                // bu yüzden kimliği doğrulanmış bir kullanıcı şart.
                using (principalAccessor.Change(NewCashierPrincipal()))
                {
                    await orderAppService.AddPaymentAsync(order.Id, new AddPaymentDto
                    {
                        PaymentType = PaymentType.Cash,
                        Amount = withLine.TotalAmount
                    });
                }

                var closed = await orderAppService.CloseAsync(order.Id);

                closed.Status.ShouldBe((int)OrderStatus.Closed);

                // Gerçek BranchBox kompozisyonundaki ABP proxy, her başarılı satış mutasyonunu
                // aynı UoW içindeki Sync outbox'a eklemelidir.
                var syncRepository = scope.ServiceProvider.GetRequiredService<IRepository<SyncCommand, Guid>>();
                var commands = await syncRepository.GetListAsync(x => x.AggregateId == order.Id);
                commands.OrderBy(x => x.Seq).Select(x => x.CommandName).ShouldBe(new[]
                {
                    "CreateOrder",
                    "AddLine",
                    "DeliverLinesDirectly",
                    "AddPayment",
                    "CloseOrder"
                });
                commands.ShouldAllBe(command => command.Status == SyncCommandStatus.Pending);
                commands.ShouldAllBe(command => command.PayloadVersion == 2);
                var jsonOptions = new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web);
                var payloads = commands.OrderBy(x => x.Seq)
                    .Select(x => System.Text.Json.JsonSerializer.Deserialize<Restaurant.Sync.Dtos.SyncInvocationPayload>(x.PayloadJson, jsonOptions)!)
                    .ToList();
                payloads.ShouldAllBe(payload => payload.SourceResult.ValueKind == System.Text.Json.JsonValueKind.Object);
                payloads[0].PreviousCommittedSeq.ShouldBe(0);
                for (var index = 1; index < payloads.Count; index++)
                    payloads[index].PreviousCommittedSeq.ShouldBe(commands.OrderBy(x => x.Seq).ElementAt(index - 1).Seq);
            }
        });
    }

    private static ClaimsPrincipal NewCashierPrincipal()
    {
        var identity = new ClaimsIdentity("smoke");
        identity.AddClaim(new Claim(AbpClaimTypes.UserId, Guid.NewGuid().ToString()));
        identity.AddClaim(new Claim(AbpClaimTypes.UserName, "smoke-kasiyer"));

        return new ClaimsPrincipal(identity);
    }

    private static async Task<Guid> SeedBranchAsync(IServiceProvider services)
    {
        var repository = services.GetRequiredService<IRepository<OrganizationUnit, Guid>>();

        var branch = new OrganizationUnit(Guid.NewGuid(), "Smoke Test Şubesi");
        typeof(OrganizationUnit).GetProperty(nameof(OrganizationUnit.Code))!.SetValue(branch, "SMOKE-01");

        await repository.InsertAsync(branch, autoSave: true);
        return branch.Id;
    }

    private static async Task<Guid> SeedProductVariantAsync(IServiceProvider services)
    {
        var categoryRepository = services.GetRequiredService<IRepository<ProductCategory, Guid>>();
        var productsAppService = services.GetRequiredService<IProductsAppService>();

        var category = new ProductCategory(Guid.NewGuid(), "Smoke Kategori", "SMOKE-CAT");
        await categoryRepository.InsertAsync(category, autoSave: true);

        var product = await productsAppService.CreateAsync(new CreateProductDto
        {
            Name = "Smoke Ürün",
            Code = "SMOKE-PRD",
            CategoryId = category.Id,
            Price = 100m,
            Unit = "adet",
            Currency = "TRY"
        });

        var variants = await services.GetRequiredService<IProductVariantsAppService>().GetListAsync(product.Id);

        // Varsayılan stok modu Recipe'dir ve reçeteli ürün mutfaktan geçmeden teslim edilemez
        // (bkz. OrderAppService.DeliverLinesDirectlyAsync). Smoke testi mutfak akışını değil kutu
        // kompozisyonunu doğruladığından, doğrudan teslim edilebilen bir ürün kullanılır.
        var variantRepository = services.GetRequiredService<IRepository<ProductVariant, Guid>>();
        var variant = await variantRepository.GetAsync(variants[0].Id);
        variant.SetStockMode(ProductStockMode.None, null, null, null);
        await variantRepository.UpdateAsync(variant, autoSave: true);

        return variant.Id;
    }
}
