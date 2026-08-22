using Restaurant.Inventory.Services;
using Restaurant.Shared.Enums;
using Restaurant.Shared.Organizations;
using Shouldly;
using System;
using System.Threading.Tasks;
using Volo.Abp.Authorization.Permissions;
using Xunit;

namespace Restaurant.Inventory.Tests.DomainServices
{
    /// <summary>
    /// bkz. REST-211 - gerçek StockVisibilityGuard sınıfı DOĞRUDAN (DI konteynerinden değil,
    /// elle) örneklenir: InventoryTestsModule test host'ta IStockVisibilityGuard'ı
    /// FakeStockVisibilityGuard ile DEĞİŞTİRDİğinden (bkz. AppService testleri), gerçek sınıf
    /// buradan resolve edilemez. Ayrıca AddAlwaysAllowAuthorization() TÜM izin kontrollerini
    /// true döndürdüğünden, "donuk + izinsiz -> gizli" dalı bu test host'unda TETİKLENEMEZ -
    /// bu bilinen bir sınırlamadır (bkz. plan). Burada yalnızca "izin verilmişse donuk şube bile
    /// gizlenmez" ve boş girdi kısayolu doğrulanabilir; AppService testleri (FakeStockVisibilityGuard
    /// üzerinden) tüketim tarafını (maskeleme/filtreleme) zaten kapsıyor.
    /// </summary>
    public class StockVisibilityGuard_Tests : InventoryIntegrationTestBase
    {
        private readonly IPermissionChecker _permissionChecker;
        private readonly BranchOperationStateManager _branchOperationStateManager;
        private readonly StockVisibilityGuard _guard;

        public StockVisibilityGuard_Tests()
        {
            _permissionChecker = GetRequiredService<IPermissionChecker>();
            _branchOperationStateManager = GetRequiredService<BranchOperationStateManager>();
            _guard = new StockVisibilityGuard(_permissionChecker, _branchOperationStateManager);
        }

        [Fact]
        public async Task Should_Return_Empty_When_No_OrganizationUnitIds_Provided()
        {
            var result = await _guard.GetHiddenOrganizationUnitIdsAsync(Array.Empty<Guid>());

            result.ShouldBeEmpty();
        }

        [Fact]
        public async Task Should_Not_Hide_Frozen_Branch_When_User_Has_ViewSystemStock_Permission()
        {
            // bkz. InventoryTestsModule.ConfigureAuthorization - AddAlwaysAllowAuthorization()
            // bu test host'unda TÜM IsGrantedAsync çağrılarını true döndürür; bu test tam olarak
            // o "yetkili kullanıcı" yolunu (StockVisibilityGuard'ın erken-çıkış dalını) kanıtlar.
            var organizationUnitId = Guid.NewGuid();
            await _branchOperationStateManager.FreezeAsync(
                organizationUnitId, BranchFreezeReason.StockCount, referenceId: null, Guid.NewGuid());

            var result = await _guard.GetHiddenOrganizationUnitIdsAsync(new[] { organizationUnitId });

            result.ShouldBeEmpty();
        }
    }
}
