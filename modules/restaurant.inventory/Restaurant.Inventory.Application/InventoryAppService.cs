using Restaurant.Inventory.Localization;
using Volo.Abp.Application.Services;

namespace Restaurant.Inventory;

public abstract class AppService : ApplicationService
{
    protected AppService()
    {
        LocalizationResource = typeof(InventoryResource);
        ObjectMapperContext = typeof(InventoryApplicationModule);
    }
}
