using Microsoft.Extensions.DependencyInjection;
using Restaurant.Shared.Data;
using Restaurant.Sync.Bootstrap;
using Restaurant.Sync.Entities;
using System;
using System.Threading.Tasks;
using Volo.Abp.AspNetCore.TestBase;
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
