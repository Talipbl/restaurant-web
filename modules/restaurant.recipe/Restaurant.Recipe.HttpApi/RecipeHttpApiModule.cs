using Microsoft.Extensions.DependencyInjection;
using Volo.Abp.AspNetCore.Mvc;
using Volo.Abp.Modularity;

namespace Restaurant.Recipe;

[DependsOn(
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