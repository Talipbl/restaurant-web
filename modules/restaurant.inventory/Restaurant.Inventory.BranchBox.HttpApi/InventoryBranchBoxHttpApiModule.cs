using Localization.Resources.AbpUi;
using Microsoft.Extensions.DependencyInjection;
using Restaurant.Inventory.Localization;
using Volo.Abp.AspNetCore.Mvc;
using Volo.Abp.Localization;
using Volo.Abp.Modularity;

namespace Restaurant.Inventory;

/// <summary>
/// Inventory modülünün şube kutusunda sunulabilen HTTP yüzeyi: stok geçmişi/tanım okumaları ve
/// açıkça izin verilen operasyonel stok yazmaları.
///
/// <para>
/// Neden ayrı bir proje: <c>InventoryHttpApiModule</c>'ü referanslamak bütün yönetim yazma uçlarını
/// şube LAN'ına map'lerdi. Ara katmanla 404'e düşürmek yetmez, <b>perdelemek kaldırmak değildir</b>:
/// ara katman kaldırılsa ya da önek yanlışlıkla <c>AllowedApiPrefixes</c>'e yazılsa yüzey açılırdı.
/// </para>
///
/// <para>
/// Operasyonel yazmalar <c>[SyncCommand]</c> taşır ve aynı transaction'da outbox'a alınır.
/// Hammadde, tedarikçi, satınalma, alerjen ve ayar yönetimi bulut otoritesindedir.
/// <b>Bu projeye controller eklemek, o uç noktayı ŞUBE LAN'INA AÇMAK demektir.</b>
/// </para>
/// </summary>
[DependsOn(
    typeof(InventoryApplicationContractsModule),
    typeof(AbpAspNetCoreMvcModule)
)]
public class InventoryBranchBoxHttpApiModule : AbpModule
{
    public override void PreConfigureServices(ServiceConfigurationContext context)
    {
        PreConfigure<IMvcBuilder>(options =>
        {
            options.AddApplicationPartIfNotExists(typeof(InventoryBranchBoxHttpApiModule).Assembly);
        });
    }

    public override void ConfigureServices(ServiceConfigurationContext context)
    {
        Configure<AbpLocalizationOptions>(options =>
        {
            options.Resources
                .Get<InventoryResource>()
                .AddBaseTypes(typeof(AbpUiResource));
        });
    }
}
