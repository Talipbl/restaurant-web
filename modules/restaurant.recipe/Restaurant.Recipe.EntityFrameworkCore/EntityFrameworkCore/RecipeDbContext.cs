using Microsoft.EntityFrameworkCore;
using Restaurant.Shared.EntityFrameworkCore;
using Volo.Abp.Data;

namespace Restaurant.Recipes.EntityFrameworkCore;

[ConnectionStringName(RecipeDbProperties.ConnectionStringName)]
public class RecipeDbContext : OrganizationUnitFilteredDbContext<RecipeDbContext>, IRecipeDbContext
{
    /* Add DbSet for each Aggregate Root here. Example:
     * public DbSet<Question> Questions { get; set; }
     */
    public DbSet<Recipe> Recipes { get; set; }

    public DbSet<RecipeVersion> RecipeVersions { get; set; }

    public RecipeDbContext(DbContextOptions<RecipeDbContext> options)
        : base(options)
    {

    }

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        builder.ConfigureRecipe();
    }
}
