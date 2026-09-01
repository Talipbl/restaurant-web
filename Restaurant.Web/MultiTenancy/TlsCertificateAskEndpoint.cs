using Microsoft.AspNetCore.Http;
using Restaurant.Shared.MultiTenancy;

namespace Restaurant.Web.MultiTenancy;

/// <summary>
/// Caddy’nin on-demand TLS için kullandığı “ask” uç noktasıdır. 
/// Gelen domain sorgusunu normalize eder, tenant’a ait doğrulanmış bir alan adıysa 200 OK, değilse 403 Forbidden döner. 
/// Bu sayede yalnızca izinli hostlar için sertifika alınması sağlanır.
/// </summary>
public static class TlsCertificateAskEndpoint
{
    public static async Task HandleAsync(HttpContext context)
    {
        var domain = context.Request.Query["domain"].ToString();
        var hostname = string.IsNullOrWhiteSpace(domain) ? null : TenantHostnameNormalizer.Normalize(domain);

        var tenantId = hostname == null
            ? null
            : await context.RequestServices
                .GetRequiredService<VerifiedTenantDomainLookup>()
                .FindTenantIdAsync(hostname);

        context.Response.StatusCode = tenantId != null
            ? StatusCodes.Status200OK
            : StatusCodes.Status403Forbidden;
    }
}
