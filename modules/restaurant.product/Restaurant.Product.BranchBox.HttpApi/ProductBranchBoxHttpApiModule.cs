using Localization.Resources.AbpUi;
using Microsoft.Extensions.DependencyInjection;
using Restaurant.Products.Localization;
using Volo.Abp.AspNetCore.Mvc;
using Volo.Abp.Localization;
using Volo.Abp.Modularity;

namespace Restaurant.Products;

/// <summary>
/// Product modülünün şube kutusunda sunulabilen HTTP yüzeyi: POS'un kataloğu OKUMASI.
///
/// <para>
/// Neden ayrı bir proje (emsal <c>SharedBranchBoxHttpApiModule</c>): modülü referanslamak TÜM
/// controller'larını map'ler; <c>ProductHttpApiModule</c> ürün, fiyat, kategori, menü, kampanya
/// ve modifiye YAZMA uçlarını şube LAN'ına açardı. Bunlar <c>[SyncCommand]</c> taşımaz, kutuda
/// yazılan buluta gitmez. Önek bazlı beyaz liste de bunu perdelemez (<c>/api/products</c> altındaki
/// her fiil geçer; <c>docs/pitfalls.md</c> → "Kiracı/şube izolasyonu ve HTTP yüzeyi").
/// </para>
///
/// <para>
/// Katalog bulut otoritesindedir ve kutuya <c>CatalogSyncWorker</c> ile iner (bkz. ADR.md →
/// ŞUBE KUTUSU). <b>Bu projeye controller eklemek, o uç noktayı ŞUBE LAN'INA AÇMAK demektir.</b>
/// </para>
/// </summary>
[DependsOn(
    typeof(ProductApplicationContractsModule),
    typeof(AbpAspNetCoreMvcModule)
)]
public class ProductBranchBoxHttpApiModule : AbpModule
{
    public override void PreConfigureServices(ServiceConfigurationContext context)
    {
        PreConfigure<IMvcBuilder>(options =>
        {
            options.AddApplicationPartIfNotExists(typeof(ProductBranchBoxHttpApiModule).Assembly);
        });
    }

    public override void ConfigureServices(ServiceConfigurationContext context)
    {
        Configure<AbpLocalizationOptions>(options =>
        {
            options.Resources
                .Get<ProductResource>()
                .AddBaseTypes(typeof(AbpUiResource));
        });
    }
}
