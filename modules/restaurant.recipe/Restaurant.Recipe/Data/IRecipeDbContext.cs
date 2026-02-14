using Volo.Abp.Data;
using Volo.Abp.EntityFrameworkCore;

namespace Restaurant.Recipe.Data;

[ConnectionStringName(RecipeDbProperties.ConnectionStringName)]
public interface IRecipeDbContext : IEfCoreDbContext
{
    /* Add DbSet for each Aggregate Root here. Example:
     * DbSet<Question> Questions { get; }
     */
}
