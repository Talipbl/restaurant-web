using Restaurant.Shared.Localization;
using Volo.Abp.Application.Services;

namespace Restaurant.Shared;

public abstract class AppService: ApplicationService
{
    protected AppService()
    {
        LocalizationResource = typeof(SharedResource);
        ObjectMapperContext = typeof(SharedApplicationModule);
    }
}
