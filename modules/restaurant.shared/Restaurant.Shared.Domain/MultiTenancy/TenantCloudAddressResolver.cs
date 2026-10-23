using System;
using System.Threading.Tasks;
using Microsoft.Extensions.Configuration;
using Restaurant.Shared.Onboarding;
using Volo.Abp.DependencyInjection;
using Volo.Abp.MultiTenancy;

namespace Restaurant.Shared.MultiTenancy;

/// <summary>
/// Kiracının bulut adresi (kök URL): doğrulanmış birincil özel alan adı varsa o, yoksa
/// <c>&lt;kiracı adı&gt;.&lt;App:RootDomain&gt;</c>. Seçim davet bağlantısıyla aynı kuraldır
/// (<see cref="OnboardingInviteLinkBuilder.ResolveHostname"/>).
///
/// <para>
/// Port <c>App:SelfUrl</c>'den gelir ve 443 değilse adrese eklenir: üretimde adres yalnız alan
/// adıdır, geliştirme bulutunda ise port olmadan kutu buluta ulaşamaz. Sonuç <c>/</c> ile biter.
/// </para>
/// </summary>
public class TenantCloudAddressResolver : ITransientDependency
{
    private readonly TenantDomainManager _tenantDomainManager;
    private readonly ITenantStore _tenantStore;
    private readonly IConfiguration _configuration;

    public TenantCloudAddressResolver(
        TenantDomainManager tenantDomainManager,
        ITenantStore tenantStore,
        IConfiguration configuration)
    {
        _tenantDomainManager = tenantDomainManager;
        _tenantStore = tenantStore;
        _configuration = configuration;
    }

    /// <param name="tenantId">Kiracı; <c>null</c> host'tur ve kök alan adı döner.</param>
    public virtual async Task<string> GetBaseUrlAsync(Guid? tenantId)
    {
        var rootDomain = _configuration["App:RootDomain"] ?? "localhost";

        var hostname = rootDomain.Trim('.', '/');
        if (tenantId.HasValue)
        {
            var tenant = await _tenantStore.FindAsync(tenantId.Value)
                ?? throw new InvalidOperationException($"Tenant {tenantId} was not found.");

            hostname = OnboardingInviteLinkBuilder.ResolveHostname(
                await _tenantDomainManager.GetPrimaryVerifiedHostnameAsync(tenantId.Value),
                tenant.Name,
                rootDomain);
        }

        return $"https://{hostname}{GetPortSuffix()}/";
    }

    private string GetPortSuffix()
    {
        var selfUrl = _configuration["App:SelfUrl"];

        if (string.IsNullOrWhiteSpace(selfUrl)
            || !Uri.TryCreate(selfUrl, UriKind.Absolute, out var uri)
            || uri.Port == 443)
        {
            return string.Empty;
        }

        return ":" + uri.Port;
    }
}
