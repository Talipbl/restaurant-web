using Restaurant.Shared.Data;
using Restaurant.Sync.Bootstrap;
using Restaurant.Sync.Entities;
using System;
using System.Threading;
using System.Threading.Tasks;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.MultiTenancy;
using Volo.Abp.Settings;

namespace Restaurant.Sync.Tests.Bootstrap;

/// <summary>
/// İki aktivasyonun araya girmesini kuran düzenek: kurulmuşsa, onayı okuyan ilk çağrı onayı
/// okuduktan SONRA ve yazmadan ÖNCE verilen eylemi bir kez çalıştırır. Eylem ikinci aktivasyonu
/// tamamlar; ilk çağrı elindeki eski onayı yazınca onayın <c>ConcurrencyStamp</c>'ine çarpar.
/// Kurulmamışken yalnız temel davranışı çalıştırır.
/// </summary>
[Dependency(ReplaceServices = true)]
[ExposeServices(typeof(CutoverAuthorizationManager))]
public class InterleavingCutoverAuthorizationManager : CutoverAuthorizationManager
{
    private readonly CutoverConsumeInterleaving _interleaving;

    public InterleavingCutoverAuthorizationManager(
        IRepository<BranchBoxCutoverAuthorization, Guid> repository,
        IOrganizationUnitScopeProvider organizationUnitScopeProvider,
        ISettingProvider settingProvider,
        ICurrentTenant currentTenant,
        CutoverConsumeInterleaving interleaving)
        : base(repository, organizationUnitScopeProvider, settingProvider, currentTenant)
    {
        _interleaving = interleaving;
    }

    public override async Task<BranchBoxCutoverAuthorization?> FindOpenAsync(Guid branchBoxId)
    {
        var authorization = await base.FindOpenAsync(branchBoxId);

        await _interleaving.RunOnceAsync();

        return authorization;
    }
}

/// <summary>Araya girecek eylemin tutucusu. Eylem bir kez çalışır ve kendiliğinden sökülür.</summary>
public class CutoverConsumeInterleaving : ISingletonDependency
{
    private Func<Task>? _pending;

    public void Arm(Func<Task> action) => _pending = action;

    public void Disarm() => _pending = null;

    public async Task RunOnceAsync()
    {
        var action = Interlocked.Exchange(ref _pending, null);

        if (action != null)
        {
            await action();
        }
    }
}
