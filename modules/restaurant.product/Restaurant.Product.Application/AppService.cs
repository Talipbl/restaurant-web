using Restaurant.Product.Localization;
using Volo.Abp.Application.Services;

namespace Restaurant.Product;

public abstract class AppService : ApplicationService
{
    protected AppService()
    {
        LocalizationResource = typeof(ProductResource);
        ObjectMapperContext = typeof(ProductApplicationModule);
    }
}
