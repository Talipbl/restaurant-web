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
/// Neden ayrı bir proje (bkz. REST-325, emsal <c>SharedBranchBoxHttpApiModule</c>): bir modülü
/// referanslamak o modülün TÜM controller'larını map'ler. Kutu <c>ProductHttpApiModule</c>'ü
/// bütün olarak referanslarken ürün, varyant, fiyat, barkod, şube uygunluğu, kategori, departman,
/// menü, kampanya ve modifiye YAZMA uçları da şube LAN'ına açılıyordu. Bu uçların hiçbiri
/// <c>[SyncCommand]</c> taşımadığı için kutuda yapılan bir yazma buluta HİÇ gitmiyor; iki
/// veritabanı kalıcı olarak ayrışıyordu. <c>ApiAllowListMiddleware</c> önek bazlı olduğu için
/// bunu perdelemiyordu bile — <c>/api/products</c> beyaz listedeydi ve altındaki her fiil geçiyordu.
/// </para>
///
/// <para>
/// Katalog bulut otoritesindedir ve kutuya <c>CatalogSyncWorker</c> ile iner
/// (bkz. ADR.md → ŞUBE KUTUSU). Kutuda katalog yazması olmamalıdır; olsaydı bir sonraki
/// snapshot onu zaten ezerdi.
/// </para>
///
/// <para>
/// <b>Bu projeye controller eklemek, o uç noktayı ŞUBE LAN'INA AÇMAK demektir.</b> Yönetim uç
/// noktaları <c>Restaurant.Product.HttpApi</c>'de kalır ve oradan kutuya sızmaz.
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
