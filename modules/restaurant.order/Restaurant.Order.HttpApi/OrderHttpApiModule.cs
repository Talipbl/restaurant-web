using Localization.Resources.AbpUi;
using Microsoft.Extensions.DependencyInjection;
using System.Net;
using Restaurant.Order.Localization;
using Volo.Abp.AspNetCore.Mvc;
using Volo.Abp.AspNetCore.ExceptionHandling;
using Volo.Abp.Localization;
using Volo.Abp.Modularity;

namespace Restaurant.Order;

[DependsOn(
    typeof(OrderApplicationContractsModule),
    typeof(OrderBranchBoxHttpApiModule),
    typeof(AbpAspNetCoreMvcModule)
)]
public class OrderHttpApiModule : AbpModule
{
    public override void PreConfigureServices(ServiceConfigurationContext context)
    {
        PreConfigure<IMvcBuilder>(options =>
        {
            options.AddApplicationPartIfNotExists(typeof(OrderHttpApiModule).Assembly);
        });
    }

    public override void ConfigureServices(ServiceConfigurationContext context)
    {
        Configure<AbpLocalizationOptions>(options =>
        {
            options.Resources
                .Get<OrderResource>()
                .AddBaseTypes(typeof(AbpUiResource));
        });

        Configure<AbpExceptionHttpStatusCodeOptions>(options =>
        {
            options.Map(OrderErrorCodes.OrderWriteAuthorityMismatch, HttpStatusCode.Conflict);
            options.Map(OrderErrorCodes.OrderOwnershipVersionMismatch, HttpStatusCode.Conflict);
            options.Map(OrderErrorCodes.OrderOwnershipTransferNotAllowed, HttpStatusCode.Conflict);
            options.Map(OrderErrorCodes.OrderOwnershipNoOp, HttpStatusCode.Conflict);
            options.Map(OrderErrorCodes.OrderOwnershipReleaseRequiresClosedOrder, HttpStatusCode.Conflict);
        });
    }
}
