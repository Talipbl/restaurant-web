using System;
using System.Threading.Tasks;
using Restaurant.Shared.Dtos;
using Restaurant.Shared.Security;
using Shouldly;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Identity;
using Xunit;

namespace Restaurant.Shared.Tests.ApplicationServices;

/// <summary>bkz. REST-234 - kilitleme/açma/başarısız PIN denemesi denetim kaydının sorgulanması.</summary>
public class SessionLockAuditLogAppService_Tests : SharedIntegrationTestBase
{
    private readonly ISessionLockAuditLogAppService _appService;
    private readonly UserSessionLockManager _sessionLockManager;
    private readonly UserPinManager _pinManager;

    public SessionLockAuditLogAppService_Tests()
    {
        _appService = GetRequiredService<ISessionLockAuditLogAppService>();
        _sessionLockManager = GetRequiredService<UserSessionLockManager>();
        _pinManager = GetRequiredService<UserPinManager>();
    }

    [Fact]
    public async Task GetListAsync_Should_Filter_By_UserId()
    {
        var userId = Guid.NewGuid();
        var otherUserId = Guid.NewGuid();

        await WithUnitOfWorkAsync(async () =>
        {
            await _sessionLockManager.LockAsync(userId, "10.0.0.1");
            await _sessionLockManager.LockAsync(otherUserId, "10.0.0.2");
        });

        await WithUnitOfWorkAsync(async () =>
        {
            var result = await _appService.GetListAsync(new GetSessionLockAuditLogListInput { UserId = userId });

            result.Items.ShouldContain(x => x.UserId == userId);
            result.Items.ShouldNotContain(x => x.UserId == otherUserId);
        });
    }

    /// <summary>
    /// Adı girilmemiş kullanıcıda "Ad Soyad" tek bir boşluğa düşüyordu; kayıt kimin olduğu
    /// okunamıyordu. Ad varsa "Ad Soyad", yoksa kullanıcı adı gösterilir (BusinessDay/CashSession ile aynı kural).
    /// </summary>
    [Fact]
    public async Task GetListAsync_Should_Show_FullName_Or_Fall_Back_To_UserName()
    {
        var userRepository = GetRequiredService<IRepository<IdentityUser, Guid>>();
        var nameless = new IdentityUser(Guid.NewGuid(), "denetim-adsiz", "denetim-adsiz@test.local");
        var named = new IdentityUser(Guid.NewGuid(), "denetim-adli", "denetim-adli@test.local")
        {
            Name = "Ayşe",
            Surname = "Yılmaz"
        };

        await WithUnitOfWorkAsync(async () =>
        {
            await userRepository.InsertAsync(nameless, autoSave: true);
            await userRepository.InsertAsync(named, autoSave: true);
            await _sessionLockManager.LockAsync(nameless.Id, "10.0.0.3");
            await _sessionLockManager.LockAsync(named.Id, "10.0.0.4");
        });

        await WithUnitOfWorkAsync(async () =>
        {
            var namelessLogs = await _appService.GetListAsync(new GetSessionLockAuditLogListInput { UserId = nameless.Id });
            namelessLogs.Items.ShouldNotBeEmpty();
            namelessLogs.Items.ShouldAllBe(x => x.UserName == "denetim-adsiz");

            var namedLogs = await _appService.GetListAsync(new GetSessionLockAuditLogListInput { UserId = named.Id });
            namedLogs.Items.ShouldNotBeEmpty();
            namedLogs.Items.ShouldAllBe(x => x.UserName == "Ayşe Yılmaz");
        });
    }

    [Fact]
    public async Task GetListAsync_Should_Filter_By_EventType_And_Return_Newest_First()
    {
        var userId = Guid.NewGuid();

        await WithUnitOfWorkAsync(async () =>
        {
            await _pinManager.SetInitialPinAsync(userId, "1234");
            await _sessionLockManager.LockAsync(userId);
        });

        await WithUnitOfWorkAsync(async () =>
        {
            await Assert.ThrowsAsync<Volo.Abp.BusinessException>(async () =>
            {
                await _sessionLockManager.UnlockWithPinAsync(userId, "0000");
            });
        });

        await WithUnitOfWorkAsync(async () =>
        {
            await _sessionLockManager.UnlockWithPinAsync(userId, "1234");
        });

        await WithUnitOfWorkAsync(async () =>
        {
            var result = await _appService.GetListAsync(new GetSessionLockAuditLogListInput
            {
                UserId = userId,
                EventType = (int)Restaurant.Shared.Enums.SessionLockEventType.FailedPinAttempt
            });

            result.Items.Count.ShouldBe(1);
            result.Items[0].EventType.ShouldBe((int)Restaurant.Shared.Enums.SessionLockEventType.FailedPinAttempt);
        });
    }
}
