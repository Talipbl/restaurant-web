using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Restaurant.Shared.Data;
using Restaurant.Shared.Organizations;
using Restaurant.Sync.Entities;
using Restaurant.Sync.Events;
using Shouldly;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.MultiTenancy;
using Volo.Abp.Uow;
using Xunit;
using OrderEntity = Restaurant.Order.Entities.Order;

namespace Restaurant.BranchBox.Tests;

/// <summary>
/// Kutu uygulamasının kendi kaydıyla açılan tek veritabanı bağlamında olay yakalama çalışır ve olay
/// iş satırlarıyla aynı kayıtta yazılır: kayıt başarısız olursa ikisi de yoktur.
/// </summary>
public class BranchBoxEventCapture_Tests : BranchBoxIntegrationTestBase
{
    public BranchBoxEventCapture_Tests()
    {
        GetRequiredService<IOptions<SyncEventSyncOptions>>().Value.Enabled = true;
    }

    /* Spec 0009 AC-15 */

    [Fact]
    public async Task Saving_an_order_in_the_box_database_should_write_its_event()
    {
        var order = NewOrder();

        await OnBoxAsync(repository => repository.InsertAsync(order, autoSave: true));

        (await CountAsync<OrderEntity>(x => x.Id == order.Id)).ShouldBe(1);
        (await CountAsync<SyncEventOutbox>(x => x.StreamId == $"{SyncEventTypes.Order}/{order.Id}")).ShouldBe(1);
    }

    /* Spec 0009 AC-6 */

    [Fact]
    public async Task Failing_the_unit_of_work_should_leave_neither_the_order_nor_its_event()
    {
        var order = NewOrder();

        // Sipariş kendi modül bağlamında hemen kaydedilir; olay senkron modülünün bağlamına eklenir.
        // İki bağlam aynı iş biriminin transaction'ını paylaşır: iş birimi tamamlanmazsa ikisi de geri alınır.
        await Should.ThrowAsync<InvalidOperationException>(() => OnBoxAsync(async repository =>
        {
            await repository.InsertAsync(order, autoSave: true);
            throw new InvalidOperationException("iş kuralı hatası");
        }, isTransactional: true));

        (await CountAsync<OrderEntity>(x => x.Id == order.Id)).ShouldBe(0);
        (await CountAsync<SyncEventOutbox>(x => x.StreamId == $"{SyncEventTypes.Order}/{order.Id}")).ShouldBe(0);
    }

    /* Spec 0009 AC-6: aynı iş biriminin tamamlanan hâli iki kaydı da bırakır (karşı kanıt). */

    [Fact]
    public async Task Completing_a_transactional_unit_of_work_should_keep_the_order_and_its_event()
    {
        var order = NewOrder();

        await OnBoxAsync(repository => repository.InsertAsync(order, autoSave: true), isTransactional: true);

        (await CountAsync<OrderEntity>(x => x.Id == order.Id)).ShouldBe(1);
        (await CountAsync<SyncEventOutbox>(x => x.StreamId == $"{SyncEventTypes.Order}/{order.Id}")).ShouldBe(1);
    }

    private static OrderEntity NewOrder() =>
        new(Guid.NewGuid(), BranchBoxTestData.OrganizationUnitId, $"KUTU-{Guid.NewGuid():N}"[..20]);

    private async Task OnBoxAsync(Func<IRepository<OrderEntity, Guid>, Task> action, bool isTransactional = false)
    {
        using var scope = ServiceProvider.CreateScope();
        var provider = scope.ServiceProvider;
        provider.GetRequiredService<ICurrentOrganizationUnit>().Change(BranchBoxTestData.OrganizationUnitId);

        // Test host'u iş birimi transaction'ını her yerde kapatır (AlwaysDisableTransactionsUnitOfWorkManager);
        // canlı kutudaki transaction'lı iş birimi için içteki gerçek yönetici kullanılır.
        IUnitOfWorkManager manager = isTransactional
            ? provider.GetRequiredService<UnitOfWorkManager>()
            : provider.GetRequiredService<IUnitOfWorkManager>();

        using (provider.GetRequiredService<ICurrentTenant>().Change(BranchBoxTestData.TenantId))
        using (var uow = manager.Begin(requiresNew: true, isTransactional: isTransactional))
        {
            await action(provider.GetRequiredService<IRepository<OrderEntity, Guid>>());
            await uow.CompleteAsync();
        }
    }

    /// <summary>Filtresiz sayım: kutunun sipariş kayıtlarında kiracı alanı test bağlamından farklı olabilir.</summary>
    private async Task<int> CountAsync<TEntity>(System.Linq.Expressions.Expression<Func<TEntity, bool>> predicate)
        where TEntity : class, Volo.Abp.Domain.Entities.IEntity<Guid>
    {
        using var scope = ServiceProvider.CreateScope();
        var provider = scope.ServiceProvider;
        provider.GetRequiredService<ICurrentOrganizationUnit>().Change(BranchBoxTestData.OrganizationUnitId);

        using (provider.GetRequiredService<ICurrentTenant>().Change(BranchBoxTestData.TenantId))
        using (provider.GetRequiredService<IUnitOfWorkManager>().Begin(requiresNew: true))
        {
            using (provider.GetRequiredService<Volo.Abp.Data.IDataFilter>().Disable<IMultiOrganizationUnit>())
            using (provider.GetRequiredService<Volo.Abp.Data.IDataFilter>().Disable<IMultiTenant>())
            {
                var query = await provider.GetRequiredService<IRepository<TEntity, Guid>>().GetQueryableAsync();
                return query.Count(predicate);
            }
        }
    }
}
