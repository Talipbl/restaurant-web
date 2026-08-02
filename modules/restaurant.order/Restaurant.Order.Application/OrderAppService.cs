using Restaurant.Order.Localization;
using Volo.Abp.Application.Services;

namespace Restaurant.Order
{
    public abstract class AppService : ApplicationService
    {
        protected AppService()
        {
            LocalizationResource = typeof(OrderResource);
            ObjectMapperContext = typeof(OrderApplicationModule);
        }
    }
}
