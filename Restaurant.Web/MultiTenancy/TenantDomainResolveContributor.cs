using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Restaurant.Shared.MultiTenancy;
using Volo.Abp.AspNetCore.MultiTenancy;
using Volo.Abp.MultiTenancy;

namespace Restaurant.Web.MultiTenancy;

/// <summary>
/// HTTP isteklerinden kiracı kimliğini veya adını çözmek için özel bir katkı sağlayıcıdır. Bu katkı sağlayıcı, gelen HTTP isteğinin ana bilgisayar adını (host) kullanarak kiracı kimliğini veya adını çözmeye çalışır. Eğer ana bilgisayar adı kök alan adı altındaysa, bu katkı sağlayıcı subdomain resolver'a ait olduğu için çözümleme yapmaz. Aksi takdirde, VerifiedTenantDomainLookup kullanılarak kiracı kimliği bulunur ve çözümleme tamamlanır.
/// </summary>
public class TenantDomainResolveContributor : HttpTenantResolveContributorBase
{
    public const string ContributorName = "TenantDomain";

    public override string Name => ContributorName;

    protected override async Task<string?> GetTenantIdOrNameFromHttpContextOrNullAsync(
        ITenantResolveContext context, HttpContext httpContext)
    {
        if (!httpContext.Request.Host.HasValue)
        {
            return null;
        }

        var hostname = TenantHostnameNormalizer.Normalize(httpContext.Request.Host.Value);
        if (string.IsNullOrEmpty(hostname))
        {
            return null;
        }

        var configuration = context.ServiceProvider.GetRequiredService<IConfiguration>();
        var rootDomain = configuration["App:RootDomain"];
        if (!string.IsNullOrEmpty(rootDomain) && TenantHostnameNormalizer.IsUnderRootDomain(hostname, rootDomain))
        {
            // Kök alan adı altındaki host'lar subdomain resolver'a (ABP'nin Domain resolver'ı) ait.
            return null;
        }

        var lookup = context.ServiceProvider.GetRequiredService<VerifiedTenantDomainLookup>();
        var tenantId = await lookup.FindTenantIdAsync(hostname);
        if (tenantId == null)
        {
            return null;
        }

        context.Handled = true;
        return tenantId.Value.ToString();
    }
}
