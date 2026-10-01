using Restaurant.Products.Localization;
using Volo.Abp.Application.Services;

namespace Restaurant.Products;

public abstract class AppService : ApplicationService
{
    protected AppService()
    {
        LocalizationResource = typeof(ProductResource);
        ObjectMapperContext = typeof(ProductApplicationModule);
    }
}
