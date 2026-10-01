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
/// Neden ayrı bir proje (bkz. REST-325, emsal <c>SharedBranchBoxHttpApiModule</c>): kutu
/// <c>OrderHttpApiModule</c>'ü bütün olarak referanslarken masa TANIMLAMA uçları
/// (<c>POST/PUT/DELETE /api/order/tables</c>) de şube LAN'ına açılıyordu. Masa bulut
/// otoritesindeki katalog verisidir ve kutuya katalog snapshot'ıyla iner; kutuda açılan bir masa
/// buluta hiç gitmez, üstelik bir sonraki snapshot onu ezer.
/// </para>
///
/// <para>
/// <b>Bu projeye controller eklemek, o uç noktayı ŞUBE LAN'INA AÇMAK demektir.</b> Yönetim uç
/// noktaları <c>Restaurant.Order.HttpApi</c>'de kalır.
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
        // OrderController artık bu projede.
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
