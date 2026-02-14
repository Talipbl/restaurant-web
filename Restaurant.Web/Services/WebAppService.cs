using Volo.Abp.Application.Services;
using Restaurant.Web.Localization;

namespace Restaurant.Web.Services;

/* Inherit your application services from this class. */
public abstract class WebAppService : ApplicationService
{
    protected WebAppService()
    {
        LocalizationResource = typeof(WebResource);
    }
}