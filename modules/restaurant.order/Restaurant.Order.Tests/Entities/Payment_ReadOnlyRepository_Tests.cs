using System;
using Microsoft.Extensions.DependencyInjection;
using Restaurant.Order.Entities;
using Shouldly;
using Volo.Abp.Domain.Repositories;
using Xunit;

namespace Restaurant.Order.Tests.Entities;

/// <summary>
/// bkz. REST-217 kabul kriteri - "yazılabilir repository hiçbir yerde enjekte edilmiyor". Payment
/// artık [Owned] değil ama IOrderDbContext'te BİLİNÇLİ olarak DbSet&lt;Payment&gt; yok, bu yüzden
/// ABP'nin AddDefaultRepositories(includeAllEntities:true) konvansiyonu onu otomatik keşfedip
/// yazılabilir IRepository&lt;Payment, Guid&gt; kaydetmiyor - OrderEntityFrameworkCoreModule yalnızca
/// IReadOnlyRepository&lt;Payment, Guid&gt;'i elle kaydediyor. Bu test o tasarım kararını gerçek DI
/// container üzerinde doğrular (varsayıma değil).
/// </summary>
public class Payment_ReadOnlyRepository_Tests : OrderIntegrationTestBase
{
    [Fact]
    public void IReadOnlyRepository_Of_Payment_Should_Be_Resolvable()
    {
        var repository = GetRequiredService<IReadOnlyRepository<Payment, Guid>>();
        repository.ShouldNotBeNull();
    }

    [Fact]
    public void Writable_IRepository_Of_Payment_Should_Not_Be_Registered()
    {
        var repository = ServiceProvider.GetService(typeof(IRepository<Payment, Guid>));
        repository.ShouldBeNull();
    }
}
