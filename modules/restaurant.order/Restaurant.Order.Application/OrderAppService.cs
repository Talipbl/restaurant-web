using Restaurant.Order.Localization;
using Volo.Abp.Application.Services;

namespace Restaurant.Order
{
    public abstract class OrderAppService : ApplicationService
    {
        protected OrderAppService()
        {
            LocalizationResource = typeof(OrderResource);
            ObjectMapperContext = typeof(OrderApplicationModule);
        }
    }
}
