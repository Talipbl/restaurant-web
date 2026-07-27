using Microsoft.Extensions.DependencyInjection;
using Restaurant.Inventory;
using Restaurant.Products;
using Restaurant.Shared.Core;
using Volo.Abp.Application;
using Volo.Abp.Identity;
using Volo.Abp.Modularity;

namespace Restaurant.Recipes;

[DependsOn(
    typeof(ProductDomainModule),
    typeof(RecipeDomainModule),
    typeof(RecipeApplicationContractsModule),
    typeof(SharedCoreModule),
    typeof(AbpDddApplicationModule),
    typeof(AbpIdentityDomainModule)
)]
public class RecipeApplicationModule : AbpModule
{
    public override void ConfigureServices(ServiceConfigurationContext context)
    {
        // RecipeAppService DTO'ları elle kuruyor; burada hiçbir eşleme tanımı yok. Kayıt yine de
        // yapılıyor ki ileride ObjectMapper kullanılmak istendiğinde hazır olsun.
        context.Services.AddMapsterObjectMapper<RecipeApplicationModule>();
    }
}
