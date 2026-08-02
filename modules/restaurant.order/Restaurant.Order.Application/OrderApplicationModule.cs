using Microsoft.Extensions.DependencyInjection;
using Restaurant.Products;
using Restaurant.Shared.Core;
using Volo.Abp.Application;
using Volo.Abp.EventBus;
using Volo.Abp.Modularity;

namespace Restaurant.Order
{
    [DependsOn(
    typeof(OrderApplicationContractsModule),
    typeof(OrderDomainModule),
    typeof(ProductDomainModule),
    typeof(SharedCoreModule),
    typeof(AbpDddApplicationModule),
    typeof(AbpEventBusModule)
)]
    public class OrderApplicationModule : AbpModule
    {
        public override void ConfigureServices(ServiceConfigurationContext context)
        {
            // Hesaplanmış alanlar için bkz. Mappers/OrderMapsterRegister (varsa) - assembly
            // taranarak otomatik uygulanır, bire bir eşlemeler için tanım gerekmez.
            context.Services.AddMapsterObjectMapper<OrderApplicationModule>();
        }
    }
}
