using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Restaurant.Shared.Data;
using Restaurant.Shared.Organizations;
using System;
using System.Collections.Generic;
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
    /// KRİTİK EF Core sınırlaması: bir global query filter ifadesinde, DbContext'in KENDİSİ
    /// üzerinden ("this.Method()") ERİŞİLMEYEN her closure değişkeni, filtre modele TEK SEFERLİK
    /// eklenirken (OnModelCreating, process ömrü boyunca bir kez) SABİTLENİR - değişkenin işaret
    /// ettiği NESNE Singleton olsa bile, EF Core'un sorgu planı önbelleği bu değeri "dondurur" ve
    /// sonraki sorgularda yeniden değerlendirmez. Bunun tek istisnası "this" üzerinden erişilen
    /// instance metod/property'leridir - EF Core bunları HER sorguyu ÇALIŞTIRAN GERÇEK DbContext
    /// örneğine göre yeniden bağlar (ABP'nin kendi IsSoftDeleteFilterEnabled/IsMultiTenantFilterEnabled
    /// desenleriyle aynı prensip). Bu yüzden currentOu/scopeProvider'ı yerel değişkene ATAMAK YERİNE
    /// (önceki hatalı tasarım - ilk sorgudaki OU'ya sonsuza dek kilitleniyordu), her okuma "this."
    /// üzerinden instance metotlarla yapılıyor.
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

        // Guid.Empty istisnası: Herhangi bir sebeple hiçbir
        // şubeye atanmamış kayıtlar, OrganizationUnitId = Guid.Empty ile saklanıyor. Bu satırlar
        // normal eşleşme mantığına (current OU / erişilebilir OU listesi) hiçbir zaman giremez -
        // aksi halde tüm kullanıcılardan gizli kalırlar. Bu yüzden Guid.Empty, "hiçbir şubeye özel
        // değil / herkese açık" anlamına gelen bir sentinel olarak ele alınıp filtreden bağımsız
        // her zaman dahil ediliyor.
        return e =>
            !IsOrganizationUnitFilterEnabled()
            || ((IMultiOrganizationUnit)e).OrganizationUnitId == Guid.Empty
            || (GetCurrentOrganizationUnitId().HasValue
                ? GetCurrentOrganizationUnitId() == ((IMultiOrganizationUnit)e).OrganizationUnitId
                : GetAccessibleOrganizationUnitIds().Contains(((IMultiOrganizationUnit)e).OrganizationUnitId));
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

    /// <summary>
    /// "this." üzerinden çağrılan instance metodu - her sorguda LazyServiceProvider'dan TAZE
    /// olarak ICurrentOrganizationUnit çözülür (yerel değişkene atayıp closure'a hapsetmek yerine),
    /// böylece EF Core'un sorgu planı önbelleği bu değeri dondurmaz.
    /// </summary>
    private Guid? GetCurrentOrganizationUnitId()
    {
        return LazyServiceProvider.LazyGetRequiredService<ICurrentOrganizationUnit>().Id;
    }

    /// <summary>
    /// GetCurrentOrganizationUnitId ile aynı gerekçeyle "this." üzerinden çağrılan instance metodu.
    /// </summary>
    private List<Guid> GetAccessibleOrganizationUnitIds()
    {
        return LazyServiceProvider.LazyGetRequiredService<IOrganizationUnitScopeProvider>().AccessibleOrganizationUnitIds.ToList();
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
