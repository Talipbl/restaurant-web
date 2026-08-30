using System;
using System.Threading.Tasks;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Domain.Services;
using Volo.Abp.MultiTenancy;

namespace Restaurant.Shared.Onboarding;

/// <summary>
/// bkz. REST-271 - <see cref="TenantProfile"/> kaydının tek oluşturma/silme yolu.
///
/// Profil kaydı kiracıyla birlikte ÖNCEDEN açılmaz; ilk yazımda oluşturulur (bkz.
/// <see cref="GetOrCreateAsync"/>). Böylece bu özellik devreye alındığında mevcut kiracılar için
/// geriye dönük satır üretmek gerekmez - profili olmayan kiracı basitçe "profili boş" kiracıdır.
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
    ///
    /// <c>CurrentTenant.Change</c> ŞART: <see cref="TenantProfile"/> IMultiTenant olduğu için
    /// host bağlamında (TenantId = null) ABP'nin veri filtresi kiracı satırlarını gizler ve
    /// sorgu her zaman boş döner.
    /// </summary>
    public virtual async Task<TenantProfile?> FindForTenantAsync(Guid tenantId)
    {
        using (CurrentTenant.Change(tenantId))
        {
            return await _repository.FindAsync(x => x.TenantId == tenantId);
        }
    }

    /// <summary>
    /// Kiracı silindiğinde profilini de siler. <see cref="FindForTenantAsync"/> ile AYNI
    /// gerekçeyle CurrentTenant değiştirilir.
    ///
    /// HARD DELETE bilinçli: entity FullAudited olduğu için normal DeleteAsync yalnızca
    /// IsDeleted bayrağını kaldırır - yani yetkili kişinin adı, telefonu ve e-postası
    /// veritabanında DURMAYA DEVAM ederdi. Bu silmenin gerekçesi KVKK olduğuna göre verinin
    /// gerçekten gitmesi gerekiyor.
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
