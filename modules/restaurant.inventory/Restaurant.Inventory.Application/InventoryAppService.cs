using Volo.Abp.Application.Services;

namespace Restaurant.Inventory;

public abstract class InventoryAppService : ApplicationService
{
    protected InventoryAppService()
    {
        ObjectMapperContext = typeof(InventoryApplicationModule);
    }
}
