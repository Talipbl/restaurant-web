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

/// <summary>bkz. REST-230 - IUserPinAppService her zaman ÇAĞIRANIN kendi kullanıcısı üzerinde çalışır.</summary>
public class UserPinAppService_Tests : SharedIntegrationTestBase
{
    private readonly IUserPinAppService _userPinAppService;
    private readonly ICurrentPrincipalAccessor _principalAccessor;

    public UserPinAppService_Tests()
    {
        _userPinAppService = GetRequiredService<IUserPinAppService>();
        _principalAccessor = GetRequiredService<ICurrentPrincipalAccessor>();
    }

    private IDisposable SetCurrentUser(Guid userId)
    {
        var identity = new ClaimsIdentity();
        identity.AddClaim(new Claim(AbpClaimTypes.UserId, userId.ToString()));
        return _principalAccessor.Change(new ClaimsPrincipal(identity));
    }

    [Fact]
    public async Task GetStatusAsync_Should_Reflect_Whether_The_Current_User_Has_A_Pin()
    {
        var userId = Guid.NewGuid();

        await WithUnitOfWorkAsync(async () =>
        {
            using (SetCurrentUser(userId))
            {
                (await _userPinAppService.GetStatusAsync()).HasPin.ShouldBeFalse();

                await _userPinAppService.SetInitialPinAsync(new SetInitialPinDto { Pin = "1234" });

                (await _userPinAppService.GetStatusAsync()).HasPin.ShouldBeTrue();
            }
        });
    }

    [Fact]
    public async Task SetInitialPinAsync_Should_Not_Affect_Other_Users()
    {
        var userId = Guid.NewGuid();
        var otherUserId = Guid.NewGuid();

        await WithUnitOfWorkAsync(async () =>
        {
            using (SetCurrentUser(userId))
            {
                await _userPinAppService.SetInitialPinAsync(new SetInitialPinDto { Pin = "1234" });
            }

            using (SetCurrentUser(otherUserId))
            {
                (await _userPinAppService.GetStatusAsync()).HasPin.ShouldBeFalse();
            }
        });
    }

    [Fact]
    public async Task ChangePinAsync_Should_Throw_When_Current_Pin_Is_Wrong()
    {
        var userId = Guid.NewGuid();

        await WithUnitOfWorkAsync(async () =>
        {
            using (SetCurrentUser(userId))
            {
                await _userPinAppService.SetInitialPinAsync(new SetInitialPinDto { Pin = "1234" });

                var exception = await Assert.ThrowsAsync<BusinessException>(async () =>
                {
                    await _userPinAppService.ChangePinAsync(new ChangePinDto { CurrentPin = "0000", NewPin = "5678" });
                });

                exception.Code.ShouldBe("Shared:UserPin:InvalidCurrent");
            }
        });
    }

    /// <summary>bkz. REST-233 - "PIN'imi unuttum" akışı: ChangePinAsync'in aksine mevcut PIN istemez.</summary>
    [Fact]
    public async Task ResetPinAsync_Should_Set_A_New_Pin_Without_Requiring_The_Current_One()
    {
        var userId = Guid.NewGuid();

        await WithUnitOfWorkAsync(async () =>
        {
            using (SetCurrentUser(userId))
            {
                await _userPinAppService.SetInitialPinAsync(new SetInitialPinDto { Pin = "1234" });
                await _userPinAppService.ResetPinAsync(new SetInitialPinDto { Pin = "9999" });

                (await _userPinAppService.GetStatusAsync()).HasPin.ShouldBeTrue();
            }
        });
    }
}
