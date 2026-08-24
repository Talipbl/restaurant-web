using System;
using System.Threading.Tasks;
using Restaurant.Shared.Entities;
using Restaurant.Shared.Security;
using Shouldly;
using Volo.Abp;
using Xunit;

namespace Restaurant.Shared.Tests.DomainServices;

/// <summary>bkz. REST-232 - şube bazlı hareketsizlik kilidi süresi.</summary>
public class BranchSecuritySettingsManager_Tests : SharedIntegrationTestBase
{
    private readonly BranchSecuritySettingsManager _manager;

    public BranchSecuritySettingsManager_Tests()
    {
        _manager = GetRequiredService<BranchSecuritySettingsManager>();
    }

    [Fact]
    public async Task GetInactivityLockTimeoutMinutesAsync_Should_Return_The_Default_When_No_Settings_Exist()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var minutes = await _manager.GetInactivityLockTimeoutMinutesAsync(Guid.NewGuid());

            minutes.ShouldBe(BranchSecuritySettings.DefaultInactivityLockTimeoutMinutes);
        });
    }

    [Fact]
    public async Task UpdateInactivityLockTimeoutMinutesAsync_Should_Create_Then_Update_Settings()
    {
        var ouId = Guid.NewGuid();

        await WithUnitOfWorkAsync(async () =>
        {
            await _manager.UpdateInactivityLockTimeoutMinutesAsync(ouId, 10);

            (await _manager.GetInactivityLockTimeoutMinutesAsync(ouId)).ShouldBe(10);
        });

        await WithUnitOfWorkAsync(async () =>
        {
            await _manager.UpdateInactivityLockTimeoutMinutesAsync(ouId, 15);

            (await _manager.GetInactivityLockTimeoutMinutesAsync(ouId)).ShouldBe(15);
        });
    }

    [Theory]
    [InlineData(0)]
    [InlineData(121)]
    [InlineData(-5)]
    public async Task UpdateInactivityLockTimeoutMinutesAsync_Should_Reject_Out_Of_Range_Values(int invalidMinutes)
    {
        var ouId = Guid.NewGuid();

        await WithUnitOfWorkAsync(async () =>
        {
            var exception = await Assert.ThrowsAsync<BusinessException>(async () =>
            {
                await _manager.UpdateInactivityLockTimeoutMinutesAsync(ouId, invalidMinutes);
            });

            exception.Code.ShouldBe("Shared:BranchSecuritySettings:InvalidInactivityLockTimeoutMinutes");
        });
    }

    [Fact]
    public async Task Different_Branches_Should_Have_Independent_Settings()
    {
        var ouIdA = Guid.NewGuid();
        var ouIdB = Guid.NewGuid();

        await WithUnitOfWorkAsync(async () =>
        {
            await _manager.UpdateInactivityLockTimeoutMinutesAsync(ouIdA, 3);

            (await _manager.GetInactivityLockTimeoutMinutesAsync(ouIdA)).ShouldBe(3);
            (await _manager.GetInactivityLockTimeoutMinutesAsync(ouIdB)).ShouldBe(BranchSecuritySettings.DefaultInactivityLockTimeoutMinutes);
        });
    }
}
