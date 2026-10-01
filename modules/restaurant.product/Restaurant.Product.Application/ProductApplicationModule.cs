using Microsoft.Extensions.DependencyInjection;
using Restaurant.Recipes;
using Restaurant.Shared;
using Restaurant.Shared.Core;
using Volo.Abp.Application;
using Volo.Abp.Modularity;

namespace Restaurant.Products;

[DependsOn(
    typeof(ProductDomainModule),
    typeof(ProductApplicationContractsModule),
    typeof(RecipeDomainModule),
    typeof(SharedCoreModule),
    typeof(AbpDddApplicationModule)
)]
public class ProductApplicationModule : AbpModule
{
    public override void ConfigureServices(ServiceConfigurationContext context)
    {
        // Product/ProductCategory -> DTO eşlemeleri bire bir. CategoryName, Cost, ProfitMargin,
        // ProfitAmount ve ParentCategoryName alanlarının entity'de karşılığı olmadığı için
        // Mapster bunları atlar (AppService'te manuel dolduruluyor) - Ignore tanımı gerekmez.
        context.Services.AddMapsterObjectMapper<ProductApplicationModule>();
    }
}
