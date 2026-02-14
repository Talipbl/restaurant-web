using Restaurant.Recipe.Localization;
using Volo.Abp.Application.Services;

namespace Restaurant.Recipe;

public abstract class RecipeAppService : ApplicationService
{
    protected RecipeAppService()
    {
        LocalizationResource = typeof(RecipeResource);
        ObjectMapperContext = typeof(RecipeModule);
    }
}
