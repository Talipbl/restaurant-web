using System;
using System.Threading.Tasks;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Domain.Services;
using Volo.Abp.MultiTenancy;

namespace Restaurant.Shared.Onboarding;

/// <summary>
/// Kiracıya özel profil kaydının yönetimi.
/// </summary>
public class TenantProfileManager : DomainService
{
    private readonly IRepository<TenantProfile, Guid> _repository;

    public TenantProfileManager(IRepository<TenantProfile, Guid> repository)
    {
        _repository = repository;
    }

    /// <summary>Mevcut kiracının profilini getirir, yoksa oluşturur.</summary>
    public virtual async Task<TenantProfile> GetOrCreateAsync()
    {
        var tenantId = CurrentTenant.Id ?? throw new Volo.Abp.BusinessException(SharedErrorCodes.TenantProfileTenantRequired);

        var existing = await _repository.FindAsync(x => x.TenantId == tenantId);
        if (existing != null)
        {
            return existing;
        }

        return await _repository.InsertAsync(new TenantProfile(GuidGenerator.Create(), tenantId), autoSave: true);
    }

    /// <summary>Mevcut kiracının profilini getirir; yoksa null döner (yazma niyeti olmayan okumalar için).</summary>
    public virtual async Task<TenantProfile?> FindForCurrentTenantAsync()
    {
        var tenantId = CurrentTenant.Id ?? throw new Volo.Abp.BusinessException(SharedErrorCodes.TenantProfileTenantRequired);

        return await _repository.FindAsync(x => x.TenantId == tenantId);
    }

    /// <summary>
    /// Host tarafından, belirli bir kiracının profilini okur.
    /// </summary>
    public virtual async Task<TenantProfile?> FindForTenantAsync(Guid tenantId)
    {
        using (CurrentTenant.Change(tenantId))
        {
            return await _repository.FindAsync(x => x.TenantId == tenantId);
        }
    }

    /// <summary>
    /// Kiracı silindiğinde profilini de siler. <see cref="FindForTenantAsync"/> KVKK gerekçesiyle silinen kiracının profil bilgileri de silinmelidir.
    /// </summary>
    public virtual async Task DeleteForTenantAsync(Guid tenantId)
    {
        using (CurrentTenant.Change(tenantId))
        {
            var profile = await _repository.FindAsync(x => x.TenantId == tenantId);
            if (profile == null)
            {
                return;
            }

            await _repository.HardDeleteAsync(profile, autoSave: true);
        }
    }
}
