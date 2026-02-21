using Localization.Resources.AbpUi;
using Microsoft.Extensions.DependencyInjection;
using Restaurant.Recipe.Localization;
using Volo.Abp.AspNetCore.Mvc;
using Volo.Abp.Localization;
using Volo.Abp.Modularity;

namespace Restaurant.Recipe;

[DependsOn(
    typeof(RecipeApplicationContractsModule),
    typeof(AbpAspNetCoreMvcModule)
)]
public class RecipeHttpApiModule : AbpModule
{
    public override void PreConfigureServices(ServiceConfigurationContext context)
    {
        PreConfigure<IMvcBuilder>(options =>
        {
            options.AddApplicationPartIfNotExists(typeof(RecipeHttpApiModule).Assembly);
        });
    }
}