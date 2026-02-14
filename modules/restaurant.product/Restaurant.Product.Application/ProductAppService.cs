using Restaurant.Product.Localization;
using Volo.Abp.Application.Services;

namespace Restaurant.Product;

public abstract class ProductAppService : ApplicationService
{
    protected ProductAppService()
    {
        LocalizationResource = typeof(ProductResource);
        ObjectMapperContext = typeof(ProductApplicationModule);
    }
}
