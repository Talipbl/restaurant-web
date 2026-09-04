using Restaurant.Shared.MultiTenancy;
using Volo.Abp.DependencyInjection;
using Volo.Abp.MultiTenancy;
using Volo.Abp.Uow;

namespace Restaurant.Web.MultiTenancy;

public interface ICurrentTenantUrlProvider
{
    Task<string> GetRootUrlAsync();
}

/// <summary>
/// Aktif olan kiracının kök URL'sini sağlayan servis.
/// </summary>
public class CurrentTenantUrlProvider : ICurrentTenantUrlProvider, ITransientDependency
{
    private readonly ICurrentTenant _currentTenant;
    private readonly IConfiguration _configuration;
    private readonly TenantDomainManager _tenantDomainManager;
    private readonly IUnitOfWorkManager _unitOfWorkManager;

    public CurrentTenantUrlProvider(
        ICurrentTenant currentTenant,
        IConfiguration configuration,
        TenantDomainManager tenantDomainManager,
        IUnitOfWorkManager unitOfWorkManager)
    {
        _currentTenant = currentTenant;
        _configuration = configuration;
        _tenantDomainManager = tenantDomainManager;
        _unitOfWorkManager = unitOfWorkManager;
    }

    public virtual async Task<string> GetRootUrlAsync()
    {
        var rootDomain = (_configuration["App:RootDomain"] ?? "localhost").Trim('.', '/');

        if (!_currentTenant.IsAvailable)
        {
            return $"https://{rootDomain}";
        }

        // Bu servis istek başına ilk erişimde (henüz aktif
        // bir UoW yokken) çağrılabilir; repository'yi (TenantDomainManager üzerinden de olsa)
        // çıplak kullanmak sessizce başarısız olur.
        string? primaryHostname;
        using (var uow = _unitOfWorkManager.Begin(requiresNew: true, isTransactional: false))
        {
            primaryHostname = await _tenantDomainManager.GetPrimaryVerifiedHostnameAsync(_currentTenant.Id!.Value);
            await uow.CompleteAsync();
        }

        return primaryHostname != null
            ? $"https://{primaryHostname}"
            : $"https://{_currentTenant.Name}.{rootDomain}";
    }
}
