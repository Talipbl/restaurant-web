using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Restaurant.Shared.Organizations;
using System;
using System.Linq;
using System.Linq.Expressions;
using Volo.Abp.Data;
using Volo.Abp.EntityFrameworkCore;

namespace Restaurant.Shared.EntityFrameworkCore;

[ConnectionStringName(SharedDbProperties.ConnectionStringName)]
public class SharedDbContext : AbpDbContext<SharedDbContext>, ISharedDbContext
{
    /* Add DbSet for each Aggregate Root here. Example:
     * public DbSet<Question> Questions { get; set; }
     */

    public SharedDbContext(DbContextOptions<SharedDbContext> options)
        : base(options)
    {

    }

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        builder.ConfigureShared();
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
        Expression<Func<TEntity, bool>> expression = null;

        // Check if filter is enabled
        if (DataFilter?.IsEnabled<IMultiOrganizationUnit>() == true)
        {
            var filterInstance = LazyServiceProvider.LazyGetRequiredService<Data.IOrganizationUnitDataFilter>();
            var accessibleOUIds = filterInstance.OrganizationUnitIds;

            if (accessibleOUIds != null && accessibleOUIds.Any())
            {
                // Filter by accessible organization units
                Expression<Func<TEntity, bool>> ouFilter = e =>
                    accessibleOUIds.Contains(((IMultiOrganizationUnit)e).OrganizationUnitId);

                expression = ouFilter;
            }
            else
            {
                // No accessible OUs - return nothing
                Expression<Func<TEntity, bool>> emptyFilter = e => false;
                expression = emptyFilter;
            }
        }

        return expression;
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
