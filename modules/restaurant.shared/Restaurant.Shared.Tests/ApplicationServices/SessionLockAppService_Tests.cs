using System;
using System.Security.Claims;
using System.Threading.Tasks;
using Restaurant.Shared.Dtos;
using Restaurant.Shared.Security;
using Shouldly;
using Volo.Abp;
using Volo.Abp.Security.Claims;
using Xunit;

namespace Restaurant.Shared.Tests.ApplicationServices;

/// <summary>bkz. REST-231 - ISessionLockAppService her zaman ÇAĞIRANIN kendi kullanıcısı üzerinde çalışır.</summary>
public class SessionLockAppService_Tests : SharedIntegrationTestBase
{
    private readonly ISessionLockAppService _sessionLockAppService;
    private readonly IUserPinAppService _userPinAppService;
    private readonly UserSessionLockManager _sessionLockManager;
    private readonly ICurrentPrincipalAccessor _principalAccessor;

    public SessionLockAppService_Tests()
    {
        _sessionLockAppService = GetRequiredService<ISessionLockAppService>();
        _userPinAppService = GetRequiredService<IUserPinAppService>();
        _sessionLockManager = GetRequiredService<UserSessionLockManager>();
        _principalAccessor = GetRequiredService<ICurrentPrincipalAccessor>();
    }

    private IDisposable SetCurrentUser(Guid userId)
    {
        var identity = new ClaimsIdentity();
        identity.AddClaim(new Claim(AbpClaimTypes.UserId, userId.ToString()));
        return _principalAccessor.Change(new ClaimsPrincipal(identity));
    }

    [Fact]
    public async Task LockAsync_Should_Lock_Only_The_Current_User()
    {
        var userId = Guid.NewGuid();
        var otherUserId = Guid.NewGuid();

        await WithUnitOfWorkAsync(async () =>
        {
            using (SetCurrentUser(userId))
            {
                await _sessionLockAppService.LockAsync();
            }

            (await _sessionLockManager.IsLockedAsync(userId)).ShouldBeTrue();
            (await _sessionLockManager.IsLockedAsync(otherUserId)).ShouldBeFalse();
        });
    }

    [Fact]
    public async Task UnlockAsync_Should_Unlock_With_The_Correct_Pin()
    {
        var userId = Guid.NewGuid();

        await WithUnitOfWorkAsync(async () =>
        {
            using (SetCurrentUser(userId))
            {
                await _userPinAppService.SetInitialPinAsync(new SetInitialPinDto { Pin = "1234" });
                await _sessionLockAppService.LockAsync();

                await _sessionLockAppService.UnlockAsync(new VerifyPinDto { Pin = "1234" });
            }

            (await _sessionLockManager.IsLockedAsync(userId)).ShouldBeFalse();
        });
    }

    [Fact]
    public async Task UnlockAsync_Should_Throw_For_Wrong_Pin()
    {
        var userId = Guid.NewGuid();

        await WithUnitOfWorkAsync(async () =>
        {
            using (SetCurrentUser(userId))
            {
                await _userPinAppService.SetInitialPinAsync(new SetInitialPinDto { Pin = "1234" });
                await _sessionLockAppService.LockAsync();

                var exception = await Assert.ThrowsAsync<BusinessException>(async () =>
                {
                    await _sessionLockAppService.UnlockAsync(new VerifyPinDto { Pin = "0000" });
                });

                exception.Code.ShouldBe("Shared:SessionLock:InvalidPin");
            }
        });
    }
}
