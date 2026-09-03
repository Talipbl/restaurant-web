using Microsoft.Extensions.Options;
using Volo.Abp.DependencyInjection;

namespace Restaurant.SiteController.Middlewares
{
    /// <summary>
    /// Kutunun LAN'a açtığı API yüzeyini beyaz listeyle sınırlar.
    ///
    /// Neden gerekli: kutu, bulut host'uyla aynı ABP modüllerini referanslar ve bir modülü
    /// referanslamak o modülün TÜM controller'larını da map'ler. `Shared` modülü içinde kiracı ve
    /// host yönetimi uç noktaları da var (TenantDomain, TenantProfileAdmin, Onboarding,
    /// OrganizationUnit, UserPassword…). Bunlar kutuda sunulmamalıdır: şube ağı güvenilir bir ağ
    /// değildir, LAN'daki herhangi bir cihaz bu yollara ulaşır. Kiracının provizyonda sabitlenmiş
    /// olması bunu engellemez — resolver kalksa da controller map'lenir.
    ///
    /// Liste beyaz listedir: kapsam dışı her `/api/...` yolu 404 döner. Yeni bir uç noktanın kutuda
    /// açılması bilinçli bir karar olmalıdır, referans zincirinin yan etkisi değil.
    /// </summary>
    public class ApiAllowListMiddleware : IMiddleware, ITransientDependency
    {
        private const string ApiPathPrefix = "/api";

        private readonly SiteControllerOptions _options;

        public ApiAllowListMiddleware(IOptions<SiteControllerOptions> options)
        {
            _options = options.Value;
        }

        public async Task InvokeAsync(HttpContext context, RequestDelegate next)
        {
            var path = context.Request.Path;

            if (!path.StartsWithSegments(ApiPathPrefix, StringComparison.OrdinalIgnoreCase))
            {
                await next(context);
                return;
            }

            foreach (var prefix in _options.AllowedApiPrefixes)
            {
                if (path.StartsWithSegments(prefix, StringComparison.OrdinalIgnoreCase))
                {
                    await next(context);
                    return;
                }
            }

            // 403 DEĞİL 404: kutuda o uç nokta "yasak" değil, YOK. 403 dönmek, var olduğunu
            // ve yalnızca yetkinin eksik olduğunu söyleyerek gereksiz bilgi verirdi.
            context.Response.StatusCode = StatusCodes.Status404NotFound;
        }
    }
}
