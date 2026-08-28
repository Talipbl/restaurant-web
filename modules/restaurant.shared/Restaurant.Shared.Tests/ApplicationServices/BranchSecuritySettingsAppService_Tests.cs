using System;
using System.Threading.Tasks;
using Restaurant.Shared.Data;
using Restaurant.Shared.Dtos;
using Restaurant.Shared.Entities;
using Restaurant.Shared.Security;
using Shouldly;
using Xunit;

namespace Restaurant.Shared.Tests.ApplicationServices;

/// <summary>bkz. REST-232 - o anki (ambient) şubenin hareketsizlik kilidi süresi.</summary>
public class BranchSecuritySettingsAppService_Tests : SharedIntegrationTestBase
{
    private readonly IBranchSecuritySettingsAppService _appService;
    private readonly ICurrentOrganizationUnit _currentOu;

    public BranchSecuritySettingsAppService_Tests()
    {
        _appService = GetRequiredService<IBranchSecuritySettingsAppService>();
        _currentOu = GetRequiredService<ICurrentOrganizationUnit>();
    }

    [Fact]
    public async Task GetSettingsAsync_Should_Return_The_Default_When_Not_Configured()
    {
        var ouId = Guid.NewGuid();

        await WithUnitOfWorkAsync(async () =>
        {
            _currentOu.Change(ouId);

            var dto = await _appService.GetSettingsAsync();

            dto.OrganizationUnitId.ShouldBe(ouId);
            dto.InactivityLockTimeoutMinutes.ShouldBe(BranchSecuritySettings.DefaultInactivityLockTimeoutMinutes);
        });
    }

    [Fact]
    public async Task UpdateSettingsAsync_Should_Persist_And_Be_Reflected_By_GetSettingsAsync()
    {
        var ouId = Guid.NewGuid();

        await WithUnitOfWorkAsync(async () =>
        {
            _currentOu.Change(ouId);

            var updated = await _appService.UpdateSettingsAsync(new UpdateBranchSecuritySettingsDto { InactivityLockTimeoutMinutes = 8 });
            updated.InactivityLockTimeoutMinutes.ShouldBe(8);

            var fetched = await _appService.GetSettingsAsync();
            fetched.InactivityLockTimeoutMinutes.ShouldBe(8);
        });
    }
}
