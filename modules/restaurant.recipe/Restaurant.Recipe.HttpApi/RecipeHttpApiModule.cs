using Localization.Resources.AbpUi;
using Microsoft.Extensions.DependencyInjection;
using Restaurant.Recipes.Localization;
using Volo.Abp.AspNetCore.Mvc;
using Volo.Abp.Localization;
using Volo.Abp.Modularity;

namespace Restaurant.Recipes;

[DependsOn(
    typeof(RecipeApplicationContractsModule),
    typeof(RecipeBranchBoxHttpApiModule),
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