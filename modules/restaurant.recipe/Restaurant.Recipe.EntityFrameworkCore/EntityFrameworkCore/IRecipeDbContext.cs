using Microsoft.EntityFrameworkCore;
using Volo.Abp.Data;
using Volo.Abp.EntityFrameworkCore;

namespace Restaurant.Recipes.EntityFrameworkCore;

[ConnectionStringName(RecipeDbProperties.ConnectionStringName)]
public interface IRecipeDbContext : IEfCoreDbContext
{
    /* Add DbSet for each Aggregate Root here. Example:
     * DbSet<Question> Questions { get; }
     */

    DbSet<Recipe> Recipes { get; set; }

    DbSet<RecipeVersion> RecipeVersions { get; set; }
}
