using Restaurant.Recipe.Localization;
using Volo.Abp.Application.Services;

namespace Restaurant.Recipe;

public abstract class AppService : ApplicationService
{
    protected AppService()
    {
        LocalizationResource = typeof(RecipeResource);
        ObjectMapperContext = typeof(RecipeApplicationModule);
    }
}
