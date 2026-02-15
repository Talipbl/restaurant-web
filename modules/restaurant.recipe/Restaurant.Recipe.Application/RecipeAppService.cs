using Volo.Abp.Application.Services;

namespace Restaurant.Recipe;

public abstract class RecipeAppService : ApplicationService
{
    protected RecipeAppService()
    {
        ObjectMapperContext = typeof(RecipeApplicationModule);
    }
}
