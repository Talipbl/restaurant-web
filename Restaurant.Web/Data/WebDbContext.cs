using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Restaurant.Inventory.Entities;
using Restaurant.Inventory.EntityFrameworkCore;
using Restaurant.Products.Entities;
using Restaurant.Products.EntityFrameworkCore;
using Restaurant.Recipes;
using Restaurant.Recipes.EntityFrameworkCore;
using Restaurant.Shared.Data;
using Restaurant.Shared.EntityFrameworkCore;
using Restaurant.Shared.Organizations;
using System.Linq.Expressions;
using Volo.Abp.AuditLogging.EntityFrameworkCore;
using Volo.Abp.BackgroundJobs.EntityFrameworkCore;
using Volo.Abp.BlobStoring.Database.EntityFrameworkCore;
using Volo.Abp.DependencyInjection;
using Volo.Abp.EntityFrameworkCore;
using Volo.Abp.FeatureManagement.EntityFrameworkCore;
using Volo.Abp.Identity.EntityFrameworkCore;
using Volo.Abp.OpenIddict.EntityFrameworkCore;
using Volo.Abp.PermissionManagement.EntityFrameworkCore;
using Volo.Abp.SettingManagement.EntityFrameworkCore;
using Volo.Abp.TenantManagement.EntityFrameworkCore;

namespace Restaurant.Web.Data;

[ReplaceDbContext(
    typeof(IInventoryDbContext),
    typeof(IRecipeDbContext),
    typeof(IProductDbContext),
    typeof(ISharedDbContext))]
public class WebDbContext : AbpDbContext<WebDbContext>, 
    IInventoryDbContext, 
    IRecipeDbContext,
    IProductDbContext,
    ISharedDbContext
{
    
    public const string DbTablePrefix = "App";
    public const string DbSchema = null;

    // Define a DbSet for each entity of the application
    public DbSet<Ingredient> Ingredients { get; set; }
    public DbSet<StockTransaction> StockTransactions { get; set; }

    public DbSet<Recipe> Recipes { get; set; }

    public DbSet<Product> Products { get; set; }
    public DbSet<ProductCategory> ProductCategories { get; set; }
    public DbSet<Supplier> Suppliers { get; set; }

    public WebDbContext(DbContextOptions<WebDbContext> options)
        : base(options)
    {
    }

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        builder.ConfigureInventory();
        builder.ConfigureRecipe();
        builder.ConfigureProduct();
        builder.ConfigureShared();

        /* Include modules to your migration db context */

        builder.ConfigureSettingManagement();
        builder.ConfigureBackgroundJobs();
        builder.ConfigureAuditLogging();
        builder.ConfigureFeatureManagement();
        builder.ConfigurePermissionManagement();
        builder.ConfigureBlobStoring();
        builder.ConfigureIdentity();
        builder.ConfigureOpenIddict();
        builder.ConfigureTenantManagement();

        /* Configure your own entities here */
    }


    protected override bool ShouldFilterEntity<TEntity>(IMutableEntityType entityType)
    {
        // IMultiOrganizationUnit için filter uygula
        if (typeof(IMultiOrganizationUnit).IsAssignableFrom(typeof(TEntity)))
        {
            return true;
        }

        return base.ShouldFilterEntity<TEntity>(entityType);
    }

    protected override Expression<Func<TEntity, bool>>? CreateFilterExpression<TEntity>(ModelBuilder modelBuilder, EntityTypeBuilder<TEntity> entityTypeBuilder)
    {
        var expression = base.CreateFilterExpression<TEntity>(modelBuilder, entityTypeBuilder);

        // IMultiOrganizationUnit filter
        if (typeof(IMultiOrganizationUnit).IsAssignableFrom(typeof(TEntity)))
        {
            var filter = CreateOrganizationUnitFilterExpression<TEntity>();
            expression = expression == null
                ? filter
                : CombineExpressions(expression, filter);
        }

        return expression;
    }

    private Expression<Func<TEntity, bool>> CreateOrganizationUnitFilterExpression<TEntity>()
        where TEntity : class
    {
        // Filter disable edilebilsin (admin vs)
        if (DataFilter?.IsEnabled<IMultiOrganizationUnit>() != true)
        {
            return e => true;
        }

        var currentOu = LazyServiceProvider.LazyGetRequiredService<ICurrentOrganizationUnit>();
        var scopeProvider = LazyServiceProvider.LazyGetRequiredService<IOrganizationUnitScopeProvider>();

        // CurrentOU seçiliyse: daha dar filtre
        if (currentOu.Id.HasValue)
        {
            var currentId = currentOu.Id.Value;
            return e => ((IMultiOrganizationUnit)e).OrganizationUnitId == currentId;
        }

        // CurrentOU yoksa: accessible list
        // Bu list middleware'de EnsureLoadedAsync ile preload edildiği için sync okunabilir.
        var accessible = scopeProvider.AccessibleOrganizationUnitIds;

        if (accessible == null || accessible.Count == 0)
        {
            // Kullanıcının hiç OU yetkisi yok => hiçbir şey gösterme
            return e => false;
        }

        return e => accessible.Contains(((IMultiOrganizationUnit)e).OrganizationUnitId);
    }

    private Expression<Func<TEntity, bool>> CombineExpressions<TEntity>(
        Expression<Func<TEntity, bool>> expression1,
        Expression<Func<TEntity, bool>> expression2)
    {
        var parameter = Expression.Parameter(typeof(TEntity));

        var leftVisitor = new ReplaceExpressionVisitor(expression1.Parameters[0], parameter);
        var left = leftVisitor.Visit(expression1.Body);

        var rightVisitor = new ReplaceExpressionVisitor(expression2.Parameters[0], parameter);
        var right = rightVisitor.Visit(expression2.Body);

        return Expression.Lambda<Func<TEntity, bool>>(
            Expression.AndAlso(left, right), parameter);
    }

    private class ReplaceExpressionVisitor : ExpressionVisitor
    {
        private readonly Expression _oldValue;
        private readonly Expression _newValue;

        public ReplaceExpressionVisitor(Expression oldValue, Expression newValue)
        {
            _oldValue = oldValue;
            _newValue = newValue;
        }

        public override Expression Visit(Expression node)
        {
            if (node == _oldValue)
            {
                return _newValue;
            }

            return base.Visit(node);
        }
    }
}

