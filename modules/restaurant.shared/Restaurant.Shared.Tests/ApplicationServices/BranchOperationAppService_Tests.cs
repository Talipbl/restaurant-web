using System;
using System.Linq;
using System.Threading.Tasks;
using Restaurant.Shared.Enums;
using Restaurant.Shared.Organizations;
using Shouldly;
using Volo.Abp.Identity;
using Xunit;

namespace Restaurant.Shared.Tests.ApplicationServices;

public class BranchOperationAppService_Tests : SharedIntegrationTestBase
{
    private readonly IBranchOperationAppService _branchOperationAppService;
    private readonly BranchOperationStateManager _branchOperationStateManager;
    private readonly IOrganizationUnitRepository _organizationUnitRepository;
    private readonly CustomOrganizationUnitManager _organizationUnitManager;

    public BranchOperationAppService_Tests()
    {
        _branchOperationAppService = GetRequiredService<IBranchOperationAppService>();
        _branchOperationStateManager = GetRequiredService<BranchOperationStateManager>();
        _organizationUnitRepository = GetRequiredService<IOrganizationUnitRepository>();
        _organizationUnitManager = GetRequiredService<CustomOrganizationUnitManager>();
    }

    /// <summary>bkz. OrganizationUnitAppService_Tests - OU'nun (NOT NULL) Code alanı elle
    /// set edilemez (ABP'nin mühürlü setter'ı), CustomOrganizationUnitManager onu üretir.</summary>
    private async Task<OrganizationUnit> CreateOrganizationUnitAsync(string displayName)
    {
        var ou = await _organizationUnitManager.CreateAsync(displayName);
        return await _organizationUnitRepository.InsertAsync(ou, autoSave: true);
    }

    [Fact]
    public async Task Should_List_Frozen_Branches_With_DisplayName_And_HoursFrozen()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var frozenOu = await CreateOrganizationUnitAsync("Donmuş Şube");
            var unfrozenOu = await CreateOrganizationUnitAsync("Açık Şube");
            var frozenByUserId = Guid.NewGuid();

            await _branchOperationStateManager.FreezeAsync(
                frozenOu.Id, BranchFreezeReason.StockCount, referenceId: Guid.NewGuid(), frozenByUserId);
            await _branchOperationStateManager.FreezeAsync(
                unfrozenOu.Id, BranchFreezeReason.StockCount, referenceId: null, frozenByUserId);
            await _branchOperationStateManager.UnfreezeAsync(
                unfrozenOu.Id, BranchFreezeReason.StockCount, expectedReferenceId: null);

            var result = await _branchOperationAppService.GetFrozenBranchesAsync();

            result.ShouldContain(x => x.OrganizationUnitId == frozenOu.Id);
            result.ShouldNotContain(x => x.OrganizationUnitId == unfrozenOu.Id);

            var dto = result.Single(x => x.OrganizationUnitId == frozenOu.Id);
            dto.OrganizationUnitDisplayName.ShouldBe("Donmuş Şube");
            dto.FrozenReason.ShouldBe((int)BranchFreezeReason.StockCount);
            dto.FrozenAt.ShouldNotBeNull();
            dto.HoursFrozen.ShouldBeGreaterThanOrEqualTo(0);
        });
    }

    /// <summary>
    /// Not: paylaşılan SQLite in-memory veritabanı test dosyaları arasında persist olduğundan
    /// (bkz. SharedTestsModule), "liste tamamen boş" gibi global bir iddia kırılgan olurdu -
    /// diğer testler halihazırda donmuş şubeler bırakmış olabilir. Bunun yerine hiç dondurulmamış
    /// TAZE bir OU'nun listede YER ALMADIĞINI doğruluyoruz (bkz. BranchOperationStateManager_Tests
    /// ile aynı izolasyon deseni).
    /// </summary>
    [Fact]
    public async Task Should_Not_Include_Branch_That_Was_Never_Frozen()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var neverFrozenOu = await CreateOrganizationUnitAsync("Hiç Donmamış Şube");

            var result = await _branchOperationAppService.GetFrozenBranchesAsync();

            result.ShouldNotContain(x => x.OrganizationUnitId == neverFrozenOu.Id);
        });
    }
}
