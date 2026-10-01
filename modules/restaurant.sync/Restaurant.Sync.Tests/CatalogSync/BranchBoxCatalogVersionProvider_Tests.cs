using Restaurant.Order.Services;
using Restaurant.Sync.Entities;
using Shouldly;
using System;
using System.Threading.Tasks;
using Volo.Abp.Domain.Repositories;
using Xunit;

namespace Restaurant.Sync.Tests.CatalogSync;

/// <summary>
/// bkz. REST-296 dilim 3 - kutuda siparişe vurulacak katalog sürümü.
///
/// Order modülünün varsayılanı "sürüm yok"tur (bulut kataloğun kaynağıdır); kutu bu dikişi
/// kendi sağlayıcısıyla değiştirir. Bu testler değiştirmenin fiilen olduğunu ve doğru değeri
/// verdiğini doğrular.
/// </summary>
public class BranchBoxCatalogVersionProvider_Tests : SyncIntegrationTestBase
{
    private readonly ICatalogVersionProvider _provider;
    private readonly IRepository<CatalogSyncState, Guid> _stateRepository;

    public BranchBoxCatalogVersionProvider_Tests()
    {
        _provider = GetRequiredService<ICatalogVersionProvider>();
        _stateRepository = GetRequiredService<IRepository<CatalogSyncState, Guid>>();
    }

    /// <summary>Kutu host'unda çözülen sağlayıcı, Order'ın null varsayılanı OLMAMALI.</summary>
    [Fact]
    public void Box_Should_Replace_The_Default_Provider()
    {
        _provider.ShouldBeOfType<Runtime.BranchBoxCatalogVersionProvider>();
    }

    /// <summary>
    /// Hiç senkron olmamış kutuda sürüm yoktur. Uydurma bir damga vurmak, "bu sipariş şu
    /// kopyayla fiyatlandı" ifadesini yanlış yapardı.
    /// </summary>
    [Fact]
    public async Task Should_Return_Null_Before_The_First_Sync()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            (await _provider.GetCurrentVersionAsync()).ShouldBeNull();
        });
    }

    [Fact]
    public async Task Should_Return_The_Last_Synced_Version()
    {
        var version = new DateTime(2026, 9, 5, 10, 30, 0, DateTimeKind.Unspecified);

        await WithUnitOfWorkAsync(async () =>
        {
            var state = new CatalogSyncState(Guid.NewGuid(), SyncTestData.BranchId);
            state.RecordSuccess(DateTime.Now, version);

            await _stateRepository.InsertAsync(state, autoSave: true);
        });

        await WithUnitOfWorkAsync(async () =>
        {
            (await _provider.GetCurrentVersionAsync()).ShouldBe(version);
        });
    }
}
