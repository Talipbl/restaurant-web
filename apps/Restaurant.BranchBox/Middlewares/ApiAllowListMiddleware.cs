using Microsoft.Extensions.Options;
using Volo.Abp.DependencyInjection;

namespace Restaurant.BranchBox.Middlewares
{
    /// <summary>
    /// Kutunun LAN'a açtığı API yüzeyini beyaz listeyle sınırlar.
    /// </summary>
    public class ApiAllowListMiddleware : IMiddleware, ITransientDependency
    {
        private const string ApiPathPrefix = "/api";

        private readonly BranchBoxOptions _options;

        public ApiAllowListMiddleware(IOptions<BranchBoxOptions> options)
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

            // bkz. REST-319 - aktarılan geçmiş yerel ekranlarda OKUNABİLİR, ama kutuda yeni belge
            // üretilemez: aynı controller okuma ve yazmayı aynı önekte topladığı için ayrım
            // fiilden yapılıyor.
            if (IsReadRequest(context.Request.Method))
            {
                foreach (var prefix in _options.ReadOnlyApiPrefixes)
                {
                    if (path.StartsWithSegments(prefix, StringComparison.OrdinalIgnoreCase))
                    {
                        await next(context);
                        return;
                    }
                }
            }

            context.Response.StatusCode = StatusCodes.Status404NotFound;
        }

        private static bool IsReadRequest(string method) =>
            HttpMethods.IsGet(method) || HttpMethods.IsHead(method);
    }
}
