using Restaurant.Recipes.Localization;
using Volo.Abp.Application.Services;

namespace Restaurant.Recipes;

public abstract class AppService : ApplicationService
{
    protected AppService()
    {
        LocalizationResource = typeof(RecipeResource);
        ObjectMapperContext = typeof(RecipeApplicationModule);
    }
}
