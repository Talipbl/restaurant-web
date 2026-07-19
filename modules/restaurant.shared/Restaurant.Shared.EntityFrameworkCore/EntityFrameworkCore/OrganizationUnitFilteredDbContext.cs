using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Restaurant.Shared.Data;
using Restaurant.Shared.Organizations;
using System;
using System.Linq;
using System.Linq.Expressions;
using Volo.Abp.EntityFrameworkCore;

namespace Restaurant.Shared.EntityFrameworkCore;

/// <summary>
/// IMultiOrganizationUnit implement eden entity'ler için otomatik global query filter uygulayan
/// paylaşılan DbContext taban sınıfı. Şubeler arası veri izolasyonu politikasının TEK doğruluk
/// kaynağı burasıdır; production'da WebDbContext, modül testlerinde ise test-özel DbContext'ler
/// aynı davranışı sergilemek için bu sınıftan türer.
/// </summary>
public abstract class OrganizationUnitFilteredDbContext<TDbContext> : AbpDbContext<TDbContext>
    where TDbContext : AbpDbContext<TDbContext>
{
    protected OrganizationUnitFilteredDbContext(DbContextOptions<TDbContext> options)
        : base(options)
    {
    }

    protected override bool ShouldFilterEntity<TEntity>(IMutableEntityType entityType)
    {
        if (typeof(IMultiOrganizationUnit).IsAssignableFrom(typeof(TEntity)))
        {
            return true;
        }

        return base.ShouldFilterEntity<TEntity>(entityType);
    }

    protected override Expression<Func<TEntity, bool>>? CreateFilterExpression<TEntity>(ModelBuilder modelBuilder, EntityTypeBuilder<TEntity> entityTypeBuilder)
    {
        var expression = base.CreateFilterExpression<TEntity>(modelBuilder, entityTypeBuilder);

        if (typeof(IMultiOrganizationUnit).IsAssignableFrom(typeof(TEntity)))
        {
            var filter = CreateOrganizationUnitFilterExpression<TEntity>();
            expression = expression == null
                ? filter
                : CombineExpressions(expression, filter);
        }

        return expression;
    }

    /// <summary>
    /// EF Core, DbContext başına modeli (dolayısıyla buradaki filtre ifadesini) TEK SEFERLİK
    /// oluşturup cache'liyor. Bu yüzden "hangi filtre uygulanacak" kararı asla düz C# if/else ile
    /// burada, ifade ağacı oluşturulmadan ÖNCE verilemez - aksi halde o karar (ör. "current OU seçili
    /// değil, accessible listesi de boş, hiçbir şey gösterme") ilk sorgu anına sonsuza dek kilitlenir.
    /// Bunun yerine TEK bir koşullu (ternary) ifade döndürülüyor; currentOu/scopeProvider/DataFilter
    /// captured OBJECT REFERANSLARI olduğundan, EF Core bunları HER SORGUDA canlı olarak okur.
    /// </summary>
    private Expression<Func<TEntity, bool>> CreateOrganizationUnitFilterExpression<TEntity>()
        where TEntity : class
    {
        // LazyServiceProvider, context DI dışında (ör. göç/şema oluşturma amacıyla `new` ile)
        // oluşturulduğunda set edilmemiş olabilir; bu durumda DataFilter'a erişmeden filtreyi pasif geç.
        if (LazyServiceProvider == null)
        {
            return e => true;
        }

        var currentOu = LazyServiceProvider.LazyGetRequiredService<ICurrentOrganizationUnit>();
        var scopeProvider = LazyServiceProvider.LazyGetRequiredService<IOrganizationUnitScopeProvider>();

        return e =>
            !IsOrganizationUnitFilterEnabled()
            || (currentOu.Id.HasValue
                ? ((IMultiOrganizationUnit)e).OrganizationUnitId == currentOu.Id.Value
                : scopeProvider.AccessibleOrganizationUnitIds.Contains(((IMultiOrganizationUnit)e).OrganizationUnitId));
    }

    /// <summary>
    /// Instance metodu olarak "this" üzerinden çağrılıyor ki EF Core, cache'lenmiş filtre
    /// ifadesini her sorguda çalıştıran GERÇEK DbContext örneğine göre bunu yeniden bağlasın
    /// (aksi halde ilk model oluşturmadaki DataFilter durumuna kilitlenir).
    /// </summary>
    private bool IsOrganizationUnitFilterEnabled()
    {
        return DataFilter?.IsEnabled<IMultiOrganizationUnit>() == true;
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
