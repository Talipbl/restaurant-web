using Localization.Resources.AbpUi;
using Microsoft.Extensions.DependencyInjection;
using System.Net;
using Restaurant.Order.Localization;
using Volo.Abp.AspNetCore.ExceptionHandling;
using Volo.Abp.AspNetCore.Mvc;
using Volo.Abp.Localization;
using Volo.Abp.Modularity;

namespace Restaurant.Order;

/// <summary>
/// Order modülünün şube kutusunda sunulabilen HTTP yüzeyi: offline satışın kendisi
/// (<c>/api/order/orders</c>), masaların OKUNMASI ve aktarılan geçmişin raporları.
///
/// <para>
/// Neden ayrı bir proje (emsal <c>SharedBranchBoxHttpApiModule</c>): <c>OrderHttpApiModule</c>'ü
/// referanslamak masa TANIMLAMA uçlarını (<c>POST/PUT/DELETE /api/order/tables</c>) şube LAN'ına
/// açardı. Masa bulut otoritesindeki katalog verisidir; kutuda açılan masa buluta gitmez ve sonraki
/// snapshot onu ezer. <b>Bu projeye controller eklemek, o ucu ŞUBE LAN'INA AÇMAK demektir.</b>
/// </para>
/// </summary>
[DependsOn(
    typeof(OrderApplicationContractsModule),
    typeof(AbpAspNetCoreMvcModule)
)]
public class OrderBranchBoxHttpApiModule : AbpModule
{
    public override void PreConfigureServices(ServiceConfigurationContext context)
    {
        PreConfigure<IMvcBuilder>(options =>
        {
            options.AddApplicationPartIfNotExists(typeof(OrderBranchBoxHttpApiModule).Assembly);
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

        // Tek-yazar ihlali bir yetki sorunu değil ÇAKIŞMADIR; istemci yeniden denemez, sahibi
        // olan tarafa yönlendirir. Eşleme kutuda da geçerli olmak zorunda: 409'u üreten
        // OrderController bu projededir.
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
