using Microsoft.AspNetCore.Http;
using Restaurant.Shared.MultiTenancy;

namespace Restaurant.Web.MultiTenancy;

/// <summary>
/// Caddy'nin on-demand TLS "ask" uç noktası. Reverse proxy, ilk TLS
/// handshake'te bilmediği her hostname için buraya soru sorar: "bu hostname için sertifika alayım
/// mı?" 200 = evet, başka her şey = hayır. BU UÇ NOKTA OLMADAN on-demand TLS güvenle kurulamaz -
/// aksi halde bize yönlendirilen (ör. yanlış DNS kaydı, port taraması) rastgele her hostname için
/// sertifika istenir ve Let's Encrypt oran sınırına (haftada aynı kayıtlı alan adı için 50 sertifika)
/// takılırız.
///
/// Bilinçli olarak pipeline'ın EN BAŞINA (bkz. WebModule.OnApplicationInitialization) yerleştirildi:
/// Caddy bu isteği düz HTTP üzerinden, TLS handshake TAMAMLANMADAN ÖNCE atar - routing/tenancy/auth/
/// rate limiting/UseHttpsRedirection'ın hiçbiri buraya uygulanmamalı.
///
/// Bu uç nokta internet'e değil yalnızca reverse proxy'ye açık olmalı - reverse proxy/ağ katmanında
/// yalnızca Caddy'nin kendisinden gelen istekleri kabul edecek şekilde kısıtlanması REST-244'ün
/// altyapı (Caddyfile/güvenlik grubu) tarafındaki bir gereksinimdir, bu kod bunu garanti edemez.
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
