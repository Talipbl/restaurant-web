using Microsoft.Extensions.DependencyInjection;
using Restaurant.Devices.Entities;
using Restaurant.Products.Entities;
using Restaurant.Products.Enums;
using Restaurant.Shared.Data;
using Restaurant.Sync.Bootstrap;
using Restaurant.Sync.Entities;
using System;
using System.Threading.Tasks;
using Volo.Abp.AspNetCore.TestBase;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Timing;
using Volo.Abp.Uow;

namespace Restaurant.Sync.Tests;

/* Integration test sınıfları bundan türetilir. */
public abstract class SyncIntegrationTestBase : AbpWebApplicationFactoryIntegratedTest<TestProgram>
{
    /// <summary>
    /// Kiracının geçiş onayı. <c>prepare</c> onaysız çalışmadığı için
    /// paket üreten her test bunu önce çağırmak zorunda; kurulum tek yerde durmalı ki onay
    /// sözleşmesi değiştiğinde testler tek noktadan güncellensin.
    /// </summary>
    protected virtual async Task<BranchBoxCutoverAuthorization> ApproveCutoverAsync(
        Guid organizationUnitId,
        Guid branchBoxId)
    {
        BranchBoxCutoverAuthorization authorization = null!;

        await WithUnitOfWorkAsync(async () =>
        {
            // Onayı veren kişinin o şubeye erişebiliyor olması şart. Test
            // host'unda gerçek bir OU ağacı kurulu olmadığı için kapsamı doğrudan yazıyoruz —
            // korunan davranış "erişimi olmayan onay veremez", kapsamın NASIL hesaplandığı
            // değil (onun testi OrganizationUnitScopeProvider'da).
            ServiceProvider.GetRequiredService<IOrganizationUnitScopeProvider>()
                .CommitAccessibleOrganizationUnitIds(new[] { organizationUnitId });

            authorization = await ServiceProvider.GetRequiredService<CutoverAuthorizationManager>()
                .ApproveAsync(organizationUnitId, branchBoxId, Guid.NewGuid());
        });

        return authorization;
    }

    /// <summary>
    /// Test host'u kutunun olay yakalayıcısını da yükler; bulutta oluşmuş sayılan hazırlık verisi
    /// (açık iş günü, kasa oturumu) kutunun işlemi gibi olay üretmemeli. Bulut host'unda yakalayıcı yoktur.
    /// Kapsam başlangıç paketi kapsamıdır: bulut yazımındaki geçiş kilidi ve kurtarma denetimini de atlar,
    /// dış etkisi olan olay işleyicilerini de susturur. Bu denetimleri sınayan test bu kapsamı kullanmamalı.
    /// </summary>
    protected static IDisposable AsCloudWrite() => Restaurant.Shared.Sync.BootstrapImportScope.Begin();

    /// <summary>
    /// Enrollment kutuyu <c>Enrolled</c>'da bırakır; aktif kutu isteyen testler kutuyu bununla entity
    /// geçişleriyle (aktarım başladı → hazır → aktif) <c>Active</c> yapar. Geçiş onayı, paket ve şube
    /// sahipliği yazılmaz: eski aktarımsız enrollment da sahiplik yazmıyordu. Geçişin kendisini sınayan
    /// test bunu kullanmamalı. Kutu çağıranın kiracı bağlamında okunur.
    /// </summary>
    protected virtual async Task ActivateBoxForTestAsync(Guid boxId)
    {
        var unitOfWorkManager = ServiceProvider.GetRequiredService<IUnitOfWorkManager>();
        var repository = ServiceProvider.GetRequiredService<IRepository<BranchBox, Guid>>();
        var clock = ServiceProvider.GetRequiredService<IClock>();

        using (var uow = unitOfWorkManager.Begin())
        {
            var box = await repository.GetAsync(boxId);
            ActivateBoxForTest(box, clock.Now);
            await repository.UpdateAsync(box, autoSave: true);
            await uow.CompleteAsync();
        }
    }

    /// <summary>
    /// Şubede satışa açık, stok tüketmeyen bir ürün. Geçişi başlat şubede satışa açık ürün yokken
    /// durur (hazırlık kartı engeli); geçişi başlatan testlerin hazırlığı bunu çağırır. Ürün
    /// çağıranın kiracı bağlamında yazılır.
    /// </summary>
    protected virtual async Task CreateSaleEnabledProductAsync(Guid organizationUnitId)
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var code = Guid.NewGuid().ToString("N")[..8];

            var category = new ProductCategory(Guid.NewGuid(), $"Kategori {code}", $"CAT-{code}");
            category.SetTaxRate(0);
            await ServiceProvider.GetRequiredService<IRepository<ProductCategory, Guid>>()
                .InsertAsync(category, autoSave: true);

            var product = new Product(Guid.NewGuid(), $"Ürün {code}", $"PRD-{code}", category.Id);
            product.SetTaxRate(0);
            await ServiceProvider.GetRequiredService<IRepository<Product, Guid>>().InsertAsync(product, autoSave: true);

            var variant = new ProductVariant(Guid.NewGuid(), product.Id, null, $"VAR-{code}", 25m, "adet", "TRY", true);
            variant.SetStockMode(ProductStockMode.None, null, null, null);
            await ServiceProvider.GetRequiredService<IRepository<ProductVariant, Guid>>().InsertAsync(variant, autoSave: true);

            var link = new ProductOrganizationUnit(Guid.NewGuid(), variant.Id, organizationUnitId);
            link.Enable();
            await ServiceProvider.GetRequiredService<IRepository<ProductOrganizationUnit, Guid>>()
                .InsertAsync(link, autoSave: true);
        });
    }

    /// <summary>Henüz kaydedilmemiş, kimliği verilmiş kutuyu bellekte <c>Active</c> yapar.</summary>
    protected static void ActivateBoxForTest(BranchBox box, DateTime now)
    {
        box.BeginBootstrap(now);
        box.MarkBootstrapReady(now);
        box.Activate(now);
    }

    protected virtual Task WithUnitOfWorkAsync(Func<Task> func)
    {
        return WithUnitOfWorkAsync(new AbpUnitOfWorkOptions(), func);
    }

    protected virtual async Task WithUnitOfWorkAsync(AbpUnitOfWorkOptions options, Func<Task> action)
    {
        using (var scope = ServiceProvider.CreateScope())
        {
            var uowManager = scope.ServiceProvider.GetRequiredService<IUnitOfWorkManager>();

            using (var uow = uowManager.Begin(options))
            {
                await action();
                await uow.CompleteAsync();
            }
        }
    }
}
