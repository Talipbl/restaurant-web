using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Restaurant.Order.Services;
using Restaurant.Products;
using Restaurant.Shared.Core;
using Restaurant.Shared.Organizations;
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

            // bkz. REST-264 - Shared'ın DefaultOpenOrderCountProvider'ını (bkz. IOpenOrderCountProvider
            // sınıf üstü açıklaması) gerçek implementasyonla değiştirir - Inventory/Shared bu sözleşmeyi
            // Order'ı hiç tanımadan kullanabilsin diye.
            context.Services.Replace(ServiceDescriptor.Transient<IOpenOrderCountProvider, OrderOpenOrderCountProvider>());
        }
    }
}
