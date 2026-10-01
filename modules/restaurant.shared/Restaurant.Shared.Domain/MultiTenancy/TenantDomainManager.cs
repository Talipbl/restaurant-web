using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Microsoft.Extensions.Configuration;
using Restaurant.Shared.Enums;
using Volo.Abp;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Domain.Services;

namespace Restaurant.Shared.MultiTenancy;

/// <summary>
/// Kiracıların özel alan adlarını yönetmek için bir alan hizmeti. Bu sınıf, kiracıların özel alan adlarını oluşturma, silme, doğrulama ve birincil olarak ayarlama gibi işlemleri gerçekleştirir.
/// </summary>
public class TenantDomainManager : DomainService
{
    private readonly IRepository<TenantDomain, Guid> _repository;
    private readonly IConfiguration _configuration;
    private readonly VerifiedTenantDomainLookup _lookup;
    private readonly ITenantDomainDnsVerifier _dnsVerifier;

    public TenantDomainManager(
        IRepository<TenantDomain, Guid> repository,
        IConfiguration configuration,
        VerifiedTenantDomainLookup lookup,
        ITenantDomainDnsVerifier dnsVerifier)
    {
        _repository = repository;
        _configuration = configuration;
        _lookup = lookup;
        _dnsVerifier = dnsVerifier;
    }

    public virtual async Task<TenantDomain> CreateAsync(Guid tenantId, string rawHostname)
    {
        var hostname = TenantHostnameNormalizer.Normalize(rawHostname);

        if (string.IsNullOrEmpty(hostname) || hostname.Length > TenantDomainConsts.MaxHostnameLength)
        {
            throw new BusinessException(SharedErrorCodes.TenantDomainInvalidHostname)
                .WithData("Hostname", rawHostname);
        }

        var rootDomain = _configuration["App:RootDomain"];
        if (!string.IsNullOrEmpty(rootDomain) && TenantHostnameNormalizer.IsUnderRootDomain(hostname, rootDomain))
        {
            throw new BusinessException(SharedErrorCodes.TenantDomainRootDomainNotAllowed)
                .WithData("Hostname", hostname)
                .WithData("RootDomain", rootDomain);
        }

        var existing = await _repository.FindAsync(x => x.Hostname == hostname);
        if (existing != null)
        {
            throw new BusinessException(SharedErrorCodes.TenantDomainDuplicateHostname)
                .WithData("Hostname", hostname);
        }

        var domain = new TenantDomain(GuidGenerator.Create(), tenantId, hostname, GenerateVerificationToken());
        await _repository.InsertAsync(domain, autoSave: true);

        await _lookup.InvalidateAsync(hostname);

        return domain;
    }

    public virtual async Task DeleteAsync(Guid id)
    {
        var domain = await GetRequiredAsync(id);
        await _repository.DeleteAsync(domain, autoSave: true);
        await _lookup.InvalidateAsync(domain.Hostname);
    }

    public virtual async Task<int> DeleteAllForTenantAsync(Guid tenantId)
    {
        var domains = await _repository.GetListAsync(x => x.TenantId == tenantId);
        foreach (var domain in domains)
        {
            await _repository.DeleteAsync(domain, autoSave: true);
            await _lookup.InvalidateAsync(domain.Hostname);
        }

        return domains.Count;
    }

    public virtual async Task<TenantDomain> SetPrimaryAsync(Guid id)
    {
        var domain = await GetRequiredAsync(id);

        var others = await _repository.GetListAsync(x => x.TenantId == domain.TenantId && x.IsPrimary && x.Id != domain.Id);
        foreach (var other in others)
        {
            other.SetPrimary(false);
            await _repository.UpdateAsync(other, autoSave: false);
        }

        domain.SetPrimary(true);
        await _repository.UpdateAsync(domain, autoSave: true);
        return domain;
    }

    public virtual async Task<List<TenantDomain>> GetListAsync(Guid tenantId)
    {
        return await _repository.GetListAsync(x => x.TenantId == tenantId);
    }

    /// <summary>
    /// CurrentTenantUrlProvider'ın "kanonik URL" tercihi: doğrulanmış birincil özel alan adı varsa hostname'i, yoksa null döner (çağıran subdomain'e düşer).
    /// </summary>
    public virtual async Task<string?> GetPrimaryVerifiedHostnameAsync(Guid tenantId)
    {
        var domain = await _repository.FirstOrDefaultAsync(x =>
            x.TenantId == tenantId && x.IsPrimary && x.Status == TenantDomainStatus.Verified);

        return domain?.Hostname;
    }

    /// <summary>
    /// host admin'in "Şimdi doğrula" eylemi. Pending veya Failed durumundaki bir
    /// kayıt için de çağrılabilir (yeniden deneme). DNS sorgusu burada, İSTEK YOLUNDA çalışır -
    /// bu bilinçli: kullanıcı eylemiyle tetiklenen tek seferlik bir kontrol, periyodik/toplu bir
    /// sorgu değil (bkz. RecheckAllVerifiedAsync, o İSTEK YOLUNDA ÇALIŞMAZ).
    /// </summary>
    public virtual async Task<(TenantDomain Domain, DnsVerificationResult Result)> VerifyAsync(Guid id)
    {
        var domain = await GetRequiredAsync(id);

        var result = await _dnsVerifier.VerifyTxtRecordAsync(domain.Hostname, domain.VerificationToken);
        var success = result == DnsVerificationResult.Success;

        domain.RecordVerificationAttempt(success, Clock.Now);
        await _repository.UpdateAsync(domain, autoSave: true);
        await _lookup.InvalidateAsync(domain.Hostname);

        return (domain, result);
    }

    /// <summary>
    /// Verified kayıtları günde bir yeniden kontrol eder; TXT kaydı
    /// silinmiş/değişmişse Failed'a düşürür. Yalnızca TenantDomainRecheckWorker'dan çağrılmalı,
    /// istek yolunda ASLA - bkz. VerifyAsync'in aksine burada tüm doğrulanmış kayıtlar taranır.
    /// </summary>
    public virtual async Task RecheckAllVerifiedAsync()
    {
        var verifiedDomains = await _repository.GetListAsync(x => x.Status == TenantDomainStatus.Verified);

        foreach (var domain in verifiedDomains)
        {
            var result = await _dnsVerifier.VerifyTxtRecordAsync(domain.Hostname, domain.VerificationToken);
            var success = result == DnsVerificationResult.Success;

            domain.RecordVerificationAttempt(success, Clock.Now);
            await _repository.UpdateAsync(domain, autoSave: true);

            if (!success)
            {
                await _lookup.InvalidateAsync(domain.Hostname);
            }
        }
    }

    private async Task<TenantDomain> GetRequiredAsync(Guid id)
    {
        var domain = await _repository.FindAsync(id);
        if (domain == null)
        {
            throw new BusinessException(SharedErrorCodes.TenantDomainNotFound).WithData("Id", id);
        }

        return domain;
    }

    private static string GenerateVerificationToken()
    {
        return Guid.NewGuid().ToString("N");
    }
}
