using Localization.Resources.AbpUi;
using Microsoft.Extensions.DependencyInjection;
using Restaurant.Inventory.Localization;
using Volo.Abp.AspNetCore.Mvc;
using Volo.Abp.Localization;
using Volo.Abp.Modularity;

namespace Restaurant.Inventory;

/// <summary>
/// Inventory modülünün şube kutusunda sunulabilen HTTP yüzeyi: kutuya AKTARILAN stok geçmişinin
/// ve tanımlarının OKUNMASI (bkz. ADR.md → "Offline kapsamı: satış + salt okunur geçmiş").
///
/// <para>
/// Neden ayrı bir proje (REST-325): kutu <c>InventoryHttpApiModule</c>'ü bütün olarak
/// referanslarken mal kabul, sayım, üretim, transfer, satın alma, hammadde ve tedarikçi YAZMA
/// uçları da şube LAN'ına map'leniyordu. Bunlar <c>ApiAllowListMiddleware</c>'in fiil kısıtıyla
/// 404'e düşüyordu ama <b>perdelemek kaldırmak değildir</b>: ara katman kaldırılsa ya da bir
/// önek yanlışlıkla <c>AllowedApiPrefixes</c>'e yazılsa yüzey anında açılırdı.
/// </para>
///
/// <para>
/// Kutuda stok YAZMASININ neden hiç olmadığı ayrı ve bilinçli bir karardır: bu uçların hiçbiri
/// <c>[SyncCommand]</c> taşımıyor, yani kutuda üretilen bir mal kabulü buluta hiç gitmez.
/// Şubede fiilen gerçekleşen stok işlemlerinin kutuya taşınması REST-329'un konusudur; o iş
/// bitene kadar bu yüzey salt okunur kalır.
/// </para>
///
/// <para>
/// <b>Bu projeye controller eklemek, o uç noktayı ŞUBE LAN'INA AÇMAK demektir.</b> Yönetim uç
/// noktaları <c>Restaurant.Inventory.HttpApi</c>'de kalır.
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
