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
    /// bkz. REST-322 - kiracının geçiş onayı. <c>prepare</c> artık onaysız çalışmadığı için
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
            // Onayı veren kişinin o şubeye erişebiliyor olması şart (kabul kriteri 2). Test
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
