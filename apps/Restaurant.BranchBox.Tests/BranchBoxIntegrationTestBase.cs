using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Restaurant.Shared.Data;
using Restaurant.Sync.Entities;
using Volo.Abp.AspNetCore.TestBase;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.MultiTenancy;
using Volo.Abp.Timing;
using Volo.Abp.Uow;

namespace Restaurant.BranchBox.Tests;

/// <summary>Kutu host'unu gerçekten ayağa kaldıran entegrasyon testlerinin tabanı.</summary>
public abstract class BranchBoxIntegrationTestBase : AbpWebApplicationFactoryIntegratedTest<TestProgram>
{
    protected virtual Task WithUnitOfWorkAsync(Func<Task> func)
    {
        return WithUnitOfWorkAsync(new AbpUnitOfWorkOptions(), func);
    }

    protected virtual async Task WithUnitOfWorkAsync(AbpUnitOfWorkOptions options, Func<Task> action)
    {
        using var scope = ServiceProvider.CreateScope();
        var uowManager = scope.ServiceProvider.GetRequiredService<IUnitOfWorkManager>();

        using var uow = uowManager.Begin(options);
        await action();
        await uow.CompleteAsync();
    }

    /// <summary>
    /// bkz. REST-297 - kutuyu "az önce senkron oldu" durumuna getirir.
    ///
    /// <para>
    /// Kimlik doğrulaması gerektiren her test bunu çağırmak zorunda: çevrimdışı oturum ömrü
    /// politikası, hiç senkron olmamış kutuyu en bayat hâl sayıp girişi reddediyor. Üretimde
    /// bu doğru davranış — senkron olmamış kutuda zaten kullanıcı yoktur — ama testler
    /// kullanıcıyı doğrudan yazdığı için durumu elle kurmak gerekiyor.
    /// </para>
    /// </summary>
    protected virtual async Task MarkIdentitySyncedAsync(DateTime? syncedAt = null)
    {
        using var scope = ServiceProvider.CreateScope();
        var provider = scope.ServiceProvider;

        var currentTenant = provider.GetRequiredService<ICurrentTenant>();
        var currentOu = provider.GetRequiredService<ICurrentOrganizationUnit>();
        var uowManager = provider.GetRequiredService<IUnitOfWorkManager>();
        var clock = provider.GetRequiredService<IClock>();

        using (currentTenant.Change(BranchBoxTestData.TenantId))
        {
            currentOu.Change(BranchBoxTestData.OrganizationUnitId);

            using var uow = uowManager.Begin(requiresNew: true);

            var repository = provider.GetRequiredService<IRepository<IdentitySyncState, Guid>>();
            var query = await repository.GetQueryableAsync();
            var state = query.FirstOrDefault(x => x.OrganizationUnitId == BranchBoxTestData.OrganizationUnitId);

            // Sürüm ile "ne zaman senkron olundu" AYRI verilir: entity sürümün geriye gitmesini
            // reddediyor (saat sıçraması koruması), ama testin kurmak istediği şey geçmişte bir
            // LastSuccessAt. Sürüm her çağrıda ileri gider, damga istenen tarihe konur.
            var lastSuccessAt = syncedAt ?? clock.Now;
            var version = clock.Now;

            if (state == null)
            {
                state = new IdentitySyncState(Guid.NewGuid(), BranchBoxTestData.OrganizationUnitId);
                state.RecordSuccess(lastSuccessAt, version);
                await repository.InsertAsync(state, autoSave: true);
            }
            else
            {
                state.RecordSuccess(lastSuccessAt, version);
                await repository.UpdateAsync(state, autoSave: true);
            }

            await uow.CompleteAsync();
        }
    }
}
