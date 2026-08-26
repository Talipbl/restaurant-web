using System;
using System.Threading.Tasks;
using Microsoft.Extensions.Caching.Distributed;
using Restaurant.Shared.Enums;
using Volo.Abp.Caching;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Uow;

namespace Restaurant.Shared.MultiTenancy;

[CacheName("TenantDomains")]
public class TenantDomainCacheItem
{
    /// <summary>Null = bu hostname'e karşılık doğrulanmış bir kiracı yok (negatif önbellek).</summary>
    public Guid? TenantId { get; set; }
}

/// <summary>
/// hostname → kiracı sorgusu her istekte, kimlik doğrulamadan bile önce çalışır;
/// buraya konulacak her senkron DB sorgusu tüm uygulamanın gecikmesine doğrudan eklenir. Negatif
/// sonuçlar da (kısa TTL ile) önbelleğe alınır - aksi halde bize yönlendirilmiş ama kayıtlı olmayan
/// rastgele bir hostname'e gelen trafik her istekte DB sorgusu üretir.
/// </summary>
public class VerifiedTenantDomainLookup : ITransientDependency
{
    private static readonly TimeSpan PositiveTtl = TimeSpan.FromHours(1);
    private static readonly TimeSpan NegativeTtl = TimeSpan.FromMinutes(5);

    private readonly IDistributedCache<TenantDomainCacheItem> _cache;
    private readonly IRepository<TenantDomain, Guid> _repository;
    private readonly IUnitOfWorkManager _unitOfWorkManager;

    public VerifiedTenantDomainLookup(
        IDistributedCache<TenantDomainCacheItem> cache,
        IRepository<TenantDomain, Guid> repository,
        IUnitOfWorkManager unitOfWorkManager)
    {
        _cache = cache;
        _repository = repository;
        _unitOfWorkManager = unitOfWorkManager;
    }

    public virtual async Task<Guid?> FindTenantIdAsync(string normalizedHostname)
    {
        var cached = await _cache.GetAsync(normalizedHostname);
        if (cached != null)
        {
            return cached.TenantId;
        }

        // Bu kod, kiracı çözümlemesi sırasında (UseMultiTenancy(), UseUnitOfWork()'ten
        // ÖNCE) çalışır; ortamda AKTIF bir Unit of Work YOKTUR. Repository'yi açık bir UoW olmadan
        // kullanmak, sorgu tamamlanmadan DbContext'in dispose edilmesine (ObjectDisposedException,
        // sessizce yutulur - HttpTenantResolveContributorBase try/catch'i uyarı olarak loglar) yol
        // açıyordu; canlı testte tespit edildi (SQLite tabanlı entegrasyon testleri kendi
        // WithUnitOfWorkAsync'i sağladığı için bu sorunu YAKALAMADI).
        Guid? tenantId;
        using (var uow = _unitOfWorkManager.Begin(requiresNew: true, isTransactional: false))
        {
            tenantId = await FindVerifiedTenantIdFromDatabaseAsync(normalizedHostname);
            await uow.CompleteAsync();
        }

        await _cache.SetAsync(
            normalizedHostname,
            new TenantDomainCacheItem { TenantId = tenantId },
            new DistributedCacheEntryOptions
            {
                AbsoluteExpirationRelativeToNow = tenantId != null ? PositiveTtl : NegativeTtl
            });

        return tenantId;
    }

    /// <summary> TenantDomain create/delete/durum değişikliğinde çağrılmalı, aksi halde önbellek bayat kalır.</summary>
    public virtual async Task InvalidateAsync(string normalizedHostname)
    {
        await _cache.RemoveAsync(normalizedHostname);
    }

    private async Task<Guid?> FindVerifiedTenantIdFromDatabaseAsync(string normalizedHostname)
    {
        var domain = await _repository.FirstOrDefaultAsync(x =>
            x.Hostname == normalizedHostname && x.Status == TenantDomainStatus.Verified);

        return domain?.TenantId;
    }
}
